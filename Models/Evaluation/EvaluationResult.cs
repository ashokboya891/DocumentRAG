namespace DocumentRAG.Models.Evaluation
{
    public class EvaluationResult
    {
        public int TestCaseId { get; set; }

        public string Question { get; set; } = string.Empty;

        public string SearchQuery { get; set; } = string.Empty;

        /// <summary>False for questions the documents cannot answer (retrieval metrics are not meaningful).</summary>
        public bool Answerable { get; set; } = true;

        /// <summary>All queries used for retrieval (original, rewrite or multi-query variants).</summary>
        public List<string> SearchQueries { get; set; } = [];

        // Reranking
        public string RerankingMode { get; set; } = string.Empty;

        /// <summary>Mode actually applied (differs from RerankingMode when it fell back).</summary>
        public string AppliedRerankingMode { get; set; } = string.Empty;

        public bool RerankFellBack { get; set; }

        public string? RerankError { get; set; }

        // Retrieval metrics on the final reranked top-K child chunks
        public List<int> RetrievedChunkIndexes { get; set; } = [];

        public double PrecisionAtK { get; set; }

        public double RecallAtK { get; set; }

        public double HitRateAtK { get; set; }

        public double MrrAtK { get; set; }

        public double NdcgAtK { get; set; }

        /// <summary>
        /// Recall over the fused candidate pool BEFORE reranking. This is the ceiling
        /// any reranker can reach: if it is below 1.0, increase CandidateK or improve
        /// retrieval; if it is 1.0 but RecallAtK is lower, the reranker is the bottleneck.
        /// </summary>
        public double CandidateRecall { get; set; }

        public int CandidateCount { get; set; }

        public List<RetrievedChunk> RetrievedChunks { get; set; } = [];

        // Answer quality
        public AnswerEvaluation? Answer { get; set; }

        /// <summary>Child-context answer, only when CompareContextStrategies is true.</summary>
        public AnswerEvaluation? AlternateAnswer { get; set; }

        // Failure analysis
        public FailureAnalysisResult FailureAnalysis { get; set; } = new();

        // Latency
        /// <summary>End-to-end user-facing latency (retrieval + rerank + context + generation), excluding judges.</summary>
        public double ResponseTimeMilliseconds { get; set; }

        public double RetrievalMilliseconds { get; set; }

        public double RerankMilliseconds { get; set; }

        public double GenerationMilliseconds { get; set; }

        public Dictionary<string, double> StageTimings { get; set; } = [];
    }

    public class AnswerEvaluation
    {
        /// <summary>Parent | Child</summary>
        public string ContextStrategy { get; set; } = string.Empty;

        public int ContextChunkCount { get; set; }

        public int ContextWordCount { get; set; }

        public string GeneratedAnswer { get; set; } = string.Empty;

        public bool IsAbstention { get; set; }

        public bool? IsFaithful { get; set; }

        /// <summary>Fraction of answer claims supported by the context (0-1).</summary>
        public double? FaithfulnessScore { get; set; }

        public List<string> UnsupportedClaims { get; set; } = [];

        public string FaithfulnessReason { get; set; } = string.Empty;

        public bool? IsAnswerRelevant { get; set; }

        /// <summary>Does the answer agree with the dataset's expected answer?</summary>
        public bool? IsAnswerCorrect { get; set; }

        public string AnswerRelevanceReason { get; set; } = string.Empty;

        public double GenerationMilliseconds { get; set; }
    }
}
