using System.Collections.Concurrent;
using System.Diagnostics;
using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services;

/// <summary>Per-request overrides of <see cref="RagOptions"/> (null = use configuration).</summary>
public record RetrievalSettings
{
    public int? CandidateK { get; init; }
    public int? RerankCandidateK { get; init; }
    public int? FinalTopK { get; init; }
    public string? RerankingMode { get; init; }
    public bool? EnableQueryRewriting { get; init; }
    public bool? UseKeywordSearch { get; init; }
    public bool? UseParentContext { get; init; }
    public Guid? DocumentId { get; init; }
}

public class CandidateSet
{
    public string OriginalQuestion { get; init; } = string.Empty;
    public string SearchQuery { get; set; } = string.Empty;

    /// <summary>Fused (RRF) candidates, best first, ready for reranking.</summary>
    public List<RetrievedChunk> Candidates { get; set; } = [];

    public int VectorHitCount { get; set; }
    public int KeywordHitCount { get; set; }
    public float TopVectorScore { get; set; }

    /// <summary>True when vector similarity suggests the documents can answer the question.</summary>
    public bool IsAnswerable { get; set; }

    /// <summary>True when adaptive rewriting skipped the LLM rewrite because the original question retrieved well.</summary>
    public bool RewriteSkipped { get; set; }

    public ConcurrentDictionary<string, double> Timings { get; } = new();
}

public class PipelineResult
{
    public CandidateSet Retrieval { get; init; } = new();
    public RerankOutcome Rerank { get; init; } = default!;

    /// <summary>Reranked child chunks (used for Precision/Recall).</summary>
    public List<RetrievedChunk> SelectedChunks => Rerank.Chunks;

    /// <summary>Generation context (parents or children, within the word budget).</summary>
    public List<RetrievedChunk> Context { get; init; } = [];
}

/// <summary>
/// The single retrieval pipeline used by both /documents/search and /evaluation,
/// so evaluation measures exactly what users get:
///
///   question ─┬─ embed ─ vector top-N ─┐
///             ├─ BM25 top-N ───────────┤
///             └─ LLM rewrite ─ embed ─ vector top-N + BM25 top-N ─┤
///                                                                 ├─ weighted RRF ─ rerank ─ parent context
/// </summary>
public class RetrievalPipeline
{
    private readonly IEmbeddingService _embeddingService;
    private readonly IQdrantService _qdrantService;
    private readonly IHybridSearchService _hybridSearchService;
    private readonly IQueryRewritingService _queryRewritingService;
    private readonly RerankerRouter _rerankerRouter;
    private readonly RagOptions _options;
    private readonly ILogger<RetrievalPipeline> _logger;

    public RetrievalPipeline(
        IEmbeddingService embeddingService,
        IQdrantService qdrantService,
        IHybridSearchService hybridSearchService,
        IQueryRewritingService queryRewritingService,
        RerankerRouter rerankerRouter,
        IOptions<RagOptions> options,
        ILogger<RetrievalPipeline> logger)
    {
        _embeddingService = embeddingService;
        _qdrantService = qdrantService;
        _hybridSearchService = hybridSearchService;
        _queryRewritingService = queryRewritingService;
        _rerankerRouter = rerankerRouter;
        _options = options.Value;
        _logger = logger;
    }

    public RagOptions Options => _options;

    public async Task<PipelineResult> RunAsync(
        string question,
        RetrievalSettings? settings = null,
        CancellationToken cancellationToken = default)
    {
        settings ??= new RetrievalSettings();

        var candidates = await RetrieveCandidatesAsync(question, settings, cancellationToken);

        var rerank = await RerankAsync(candidates, settings, cancellationToken);

        var context = BuildContext(rerank.Chunks, settings, candidates.Timings);

        return new PipelineResult
        {
            Retrieval = candidates,
            Rerank = rerank,
            Context = context
        };
    }

    /// <summary>Stage 1: rewriting, vector + keyword retrieval and RRF fusion.</summary>
    public async Task<CandidateSet> RetrieveCandidatesAsync(
        string question,
        RetrievalSettings? settings = null,
        CancellationToken cancellationToken = default)
    {
        settings ??= new RetrievalSettings();

        var candidateK = Math.Max(1, settings.CandidateK ?? _options.CandidateK);
        var rerankCandidateK = Math.Max(1, settings.RerankCandidateK ?? _options.RerankCandidateK);
        var rewrite = settings.EnableQueryRewriting ?? _options.EnableQueryRewriting;
        var useKeyword = settings.UseKeywordSearch ?? true;

        var set = new CandidateSet { OriginalQuestion = question, SearchQuery = question };
        var total = Stopwatch.StartNew();

        // Rewriting is an LLM call (the slowest retrieval step).
        //  - Adaptive (RewriteBelowVectorScore > 0): search the original question first
        //    (~0.2 s) and only rewrite when it retrieves poorly.
        //  - Always (threshold 0): rewrite concurrently with the original search.
        var rewriteThreshold = _options.RewriteBelowVectorScore;
        var adaptive = rewrite && rewriteThreshold > 0;

        Task<string> StartRewrite() =>
            Timed(set, "QueryRewriting", () => _queryRewritingService.RewriteQueryAsync(question, cancellationToken));

        var rewriteTask = rewrite && !adaptive ? StartRewrite() : null;

        var originalLists = await SearchAsync(question, "Original", candidateK, useKeyword, settings.DocumentId, set, cancellationToken);

        if (adaptive)
        {
            var originalTop = originalLists.Vector.Count == 0 ? 0 : originalLists.Vector.Max(c => c.VectorScore);

            if (originalTop < rewriteThreshold)
                rewriteTask = StartRewrite();
            else
                set.RewriteSkipped = true;
        }

        var rewritten = rewriteTask == null ? question : await rewriteTask;

        var lists = new List<(List<RetrievedChunk>, double)>
        {
            (originalLists.Vector, _options.Rrf.VectorWeight),
            (originalLists.Keyword, _options.Rrf.KeywordWeight)
        };

        var allVector = new List<RetrievedChunk>(originalLists.Vector);
        var keywordHits = originalLists.Keyword.Count;

        if (rewriteTask != null && !string.Equals(rewritten.Trim(), question.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            set.SearchQuery = rewritten;

            var rewrittenLists = await SearchAsync(rewritten, "Rewritten", candidateK, useKeyword, settings.DocumentId, set, cancellationToken);

            if (_options.SearchWithOriginalAndRewritten)
            {
                lists.Add((rewrittenLists.Vector, _options.Rrf.VectorWeight));
                lists.Add((rewrittenLists.Keyword, _options.Rrf.KeywordWeight));
            }
            else
            {
                lists = [(rewrittenLists.Vector, _options.Rrf.VectorWeight), (rewrittenLists.Keyword, _options.Rrf.KeywordWeight)];
            }

            allVector.AddRange(rewrittenLists.Vector);
            keywordHits += rewrittenLists.Keyword.Count;
        }

        var fusionTimer = Stopwatch.StartNew();
        set.Candidates = _hybridSearchService.Fuse(lists, rerankCandidateK);
        set.Timings["Fusion"] = fusionTimer.Elapsed.TotalMilliseconds;

        set.VectorHitCount = allVector.Select(c => c.Key).Distinct().Count();
        set.KeywordHitCount = keywordHits;
        set.TopVectorScore = allVector.Count == 0 ? 0 : allVector.Max(c => c.VectorScore);

        // Keyword-only matches are not trusted on their own: common words like
        // "policy" match everywhere. Require semantic evidence too.
        set.IsAnswerable = set.TopVectorScore >= _options.AnswerableVectorScore;

        set.Timings["RetrievalTotal"] = total.Elapsed.TotalMilliseconds;

        _logger.LogInformation(
            "Retrieval: query '{Query}' (rewrite skipped: {Skipped}), vector hits {Vector}, keyword hits {Keyword}, top vector {Top:F3}, fused {Fused}, answerable {Answerable}.",
            set.SearchQuery,
            set.RewriteSkipped,
            set.VectorHitCount,
            set.KeywordHitCount,
            set.TopVectorScore,
            set.Candidates.Count,
            set.IsAnswerable);

        return set;
    }

    /// <summary>Stage 2: rerank fused candidates with the configured strategy.</summary>
    public async Task<RerankOutcome> RerankAsync(
        CandidateSet candidates,
        RetrievalSettings? settings = null,
        CancellationToken cancellationToken = default)
    {
        settings ??= new RetrievalSettings();

        var outcome = await _rerankerRouter.RerankAsync(
            settings.RerankingMode ?? _options.RerankingMode,
            // Rerank against the user's own words; the rewrite is only a retrieval aid.
            candidates.OriginalQuestion,
            candidates.Candidates,
            Math.Max(1, settings.FinalTopK ?? _options.FinalTopK),
            _options.MinRerankScore,
            cancellationToken);

        candidates.Timings[$"Rerank:{outcome.RequestedMode}"] = outcome.ElapsedMilliseconds;

        return outcome;
    }

    /// <summary>Stage 3: small-to-big context expansion.</summary>
    public List<RetrievedChunk> BuildContext(
        List<RetrievedChunk> selected,
        RetrievalSettings? settings = null,
        ConcurrentDictionary<string, double>? timings = null)
    {
        var timer = Stopwatch.StartNew();

        var context = ContextBuilder.Build(
            selected,
            settings?.UseParentContext ?? _options.UseParentContext,
            _options.MaxContextWords);

        if (timings != null)
            timings["ContextBuild"] = timer.Elapsed.TotalMilliseconds;

        return context;
    }

    private async Task<(List<RetrievedChunk> Vector, List<RetrievedChunk> Keyword)> SearchAsync(
        string query,
        string label,
        int candidateK,
        bool useKeyword,
        Guid? documentId,
        CandidateSet set,
        CancellationToken cancellationToken)
    {
        var vectorTask = Timed(set, $"VectorSearch:{label}", async () =>
        {
            var embeddings = await _embeddingService.GenerateEmbeddingsAsync([query]);

            if (embeddings.Length == 0 || embeddings[0].Length == 0)
                throw new InvalidOperationException("Query embedding generation failed.");

            return await _qdrantService.SearchSimilarChunksAsync(
                embeddings[0],
                candidateK,
                documentId,
                cancellationToken: cancellationToken);
        });

        var keywordTask = useKeyword
            ? Timed(set, $"KeywordSearch:{label}", () =>
                _qdrantService.SearchKeywordChunksAsync(query, candidateK, documentId, cancellationToken))
            : Task.FromResult(new List<RetrievedChunk>());

        try
        {
            await Task.WhenAll(vectorTask, keywordTask);
        }
        catch (Exception) when (vectorTask.IsCompletedSuccessfully && keywordTask.IsFaulted)
        {
            // Keyword search is an enhancement; vector results alone are still usable.
            _logger.LogWarning(keywordTask.Exception, "Keyword search failed; continuing with vector results only.");
            return (vectorTask.Result, []);
        }

        return (vectorTask.Result, keywordTask.Result);
    }

    private static async Task<T> Timed<T>(CandidateSet set, string name, Func<Task<T>> action)
    {
        var timer = Stopwatch.StartNew();

        try
        {
            return await action();
        }
        finally
        {
            set.Timings[name] = timer.Elapsed.TotalMilliseconds;
        }
    }
}
