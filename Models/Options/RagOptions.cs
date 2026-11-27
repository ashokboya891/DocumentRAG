namespace DocumentRAG.Models.Options;

/// <summary>
/// Retrieval pipeline settings, bound from the "Rag" configuration section.
/// Every value can be overridden per environment without recompiling.
/// </summary>
public class RagOptions
{
    public const string SectionName = "Rag";

    /// <summary>Candidates pulled from each retriever (vector and keyword) before fusion.</summary>
    public int CandidateK { get; set; } = 20;

    /// <summary>Candidates kept after RRF fusion and handed to the reranker.</summary>
    public int RerankCandidateK { get; set; } = 12;

    /// <summary>Final child chunks used to build the answer context.</summary>
    public int FinalTopK { get; set; } = 3;

    /// <summary>Minimum cosine similarity for a vector hit to be considered at all.</summary>
    public float MinVectorScore { get; set; } = 0.30f;

    /// <summary>
    /// Minimum best-vector-score required before the pipeline trusts that the
    /// documents contain an answer. Protects against keyword-only false positives.
    /// </summary>
    public float AnswerableVectorScore { get; set; } = 0.45f;

    /// <summary>Baseline | LLM | CrossEncoder</summary>
    public string RerankingMode { get; set; } = "CrossEncoder";

    /// <summary>Rewrite the user question with the LLM before retrieval.</summary>
    public bool EnableQueryRewriting { get; set; } = true;

    /// <summary>
    /// Adaptive rewriting: only call the LLM rewriter when the original question's best
    /// vector score is below this value. Rewriting is an LLM call on the critical path
    /// (4-6 s on gemma3:4b) and rarely helps a question that already retrieves well.
    /// 0 = always rewrite (in parallel with the original search).
    /// </summary>
    public float RewriteBelowVectorScore { get; set; } = 0.45f;

    /// <summary>
    /// Multi-query retrieval: instead of one rewrite, generate this many alternative
    /// phrasings (one LLM call), search each, and fuse all lists with RRF.
    /// 0 = off (single rewrite). Uses the same adaptive trigger as rewriting.
    /// </summary>
    public int MultiQueryCount { get; set; } = 0;

    /// <summary>
    /// Cache identical /documents/search responses for this many minutes (0 disables).
    /// The cache is cleared whenever a document is uploaded.
    /// </summary>
    public int ResponseCacheMinutes { get; set; } = 10;

    /// <summary>Search with both the original and rewritten question and fuse all lists.</summary>
    public bool SearchWithOriginalAndRewritten { get; set; } = true;

    /// <summary>Use parent chunks (broader context) instead of child chunks for generation.</summary>
    public bool UseParentContext { get; set; } = true;

    /// <summary>Approximate word budget for the context sent to the LLM.</summary>
    public int MaxContextWords { get; set; } = 1800;

    /// <summary>Drop reranked chunks whose normalized rerank score is below this value (0 disables).</summary>
    public float MinRerankScore { get; set; } = 0.0f;

    public RrfOptions Rrf { get; set; } = new();

    public Bm25Options Bm25 { get; set; } = new();

    public ChunkingOptions Chunking { get; set; } = new();
}

public class RrfOptions
{
    /// <summary>RRF damping constant k. Lower values reward top ranks more strongly.</summary>
    public int K { get; set; } = 60;

    public double VectorWeight { get; set; } = 1.0;

    public double KeywordWeight { get; set; } = 0.7;
}

public class Bm25Options
{
    public double K1 { get; set; } = 1.2;

    public double B { get; set; } = 0.75;

    /// <summary>Max points scrolled from Qdrant's full-text index before BM25 scoring.</summary>
    public int MaxScrollPoints { get; set; } = 256;
}

public class ChunkingOptions
{
    // NOTE: changing these changes child chunk indexes, which invalidates the
    // expectedRelevantChunks in Evaluation/rag-test-dataset.json. Re-label after changing.
    public int ParentChunkWords { get; set; } = 800;

    public int ChildChunkWords { get; set; } = 200;

    public int ChildOverlapWords { get; set; } = 40;
}
