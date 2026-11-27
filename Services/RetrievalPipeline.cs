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
    public float? RewriteBelowVectorScore { get; init; }
    public int? MultiQueryCount { get; init; }
    public bool? UseKeywordSearch { get; init; }
    public bool? UseParentContext { get; init; }
    public Guid? DocumentId { get; init; }
}

public class CandidateSet
{
    public string OriginalQuestion { get; init; } = string.Empty;
    public string SearchQuery { get; set; } = string.Empty;

    /// <summary>Every query that was searched: the original first, then rewrites / variants.</summary>
    public List<string> SearchQueries { get; set; } = [];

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
        var multiQueryCount = Math.Max(0, settings.MultiQueryCount ?? _options.MultiQueryCount);
        var expand = rewrite || multiQueryCount > 0;
        var useKeyword = settings.UseKeywordSearch ?? true;

        var set = new CandidateSet { OriginalQuestion = question, SearchQuery = question, SearchQueries = [question] };
        var total = Stopwatch.StartNew();

        // Query expansion (single rewrite, or multi-query variants) is an LLM call, the
        // slowest retrieval step.
        //  - Adaptive (RewriteBelowVectorScore > 0): search the original question first
        //    (~0.2 s) and only expand when it retrieves poorly.
        //  - Always (threshold 0): expand concurrently with the original search.
        var expandThreshold = settings.RewriteBelowVectorScore ?? _options.RewriteBelowVectorScore;
        var adaptive = expand && expandThreshold > 0;

        Task<List<string>> StartExpansion() => multiQueryCount > 0
            ? Timed(set, "MultiQueryGeneration", () =>
                _queryRewritingService.GenerateQueryVariantsAsync(question, multiQueryCount, cancellationToken))
            : Timed(set, "QueryRewriting", async () =>
                new List<string> { await _queryRewritingService.RewriteQueryAsync(question, cancellationToken) });

        var expansionTask = expand && !adaptive ? StartExpansion() : null;

        var originalLists = await SearchAsync(question, "Original", candidateK, useKeyword, settings.DocumentId, set, cancellationToken);

        if (adaptive)
        {
            var originalTop = originalLists.Vector.Count == 0 ? 0 : originalLists.Vector.Max(c => c.VectorScore);

            if (originalTop < expandThreshold)
                expansionTask = StartExpansion();
            else
                set.RewriteSkipped = true;
        }

        List<string> expansions = expansionTask == null ? [] : await expansionTask;

        var queries = expansions
            .Select(q => q.Trim())
            .Where(q => q.Length > 0 && !string.Equals(q, question.Trim(), StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var lists = new List<(List<RetrievedChunk>, double)>
        {
            (originalLists.Vector, _options.Rrf.VectorWeight),
            (originalLists.Keyword, _options.Rrf.KeywordWeight)
        };

        var allVector = new List<RetrievedChunk>(originalLists.Vector);
        var keywordHits = originalLists.Keyword.Count;

        if (queries.Count > 0)
        {
            set.SearchQuery = queries[0];
            set.SearchQueries.AddRange(queries);

            // All expanded queries are searched in parallel.
            var expandedLists = await Task.WhenAll(queries.Select((query, i) =>
                SearchAsync(
                    query,
                    multiQueryCount > 0 ? $"Variant{i + 1}" : "Rewritten",
                    candidateK, useKeyword, settings.DocumentId, set, cancellationToken)));

            // A single rewrite may replace the original; multi-query always keeps it,
            // since the variants are meant to add recall, not to replace the question.
            if (!_options.SearchWithOriginalAndRewritten && multiQueryCount == 0)
                lists.Clear();

            foreach (var expanded in expandedLists)
            {
                lists.Add((expanded.Vector, _options.Rrf.VectorWeight));
                lists.Add((expanded.Keyword, _options.Rrf.KeywordWeight));

                allVector.AddRange(expanded.Vector);
                keywordHits += expanded.Keyword.Count;
            }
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
