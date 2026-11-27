namespace DocumentRAG.Models.Evaluation
{
    public class EvaluationRequest
    {
        /// <summary>Final chunks kept after reranking (the K in Precision@K / Recall@K).</summary>
        public int TopK { get; set; } = 3;

        public List<int>? TestCaseIds { get; set; }

        /// <summary>Single mode for /evaluation/run: Baseline | LLM | CrossEncoder.</summary>
        public string RerankingMode { get; set; } = "CrossEncoder";

        /// <summary>
        /// Modes for /evaluation/compare. Every mode reranks the SAME candidate set per
        /// question, so differences come only from the reranker. Defaults to all three.
        /// </summary>
        public List<string>? RerankingModes { get; set; }

        /// <summary>Skip answer generation and LLM judges: fast retrieval-only benchmark.</summary>
        public bool RetrievalOnly { get; set; }

        /// <summary>Also generate and judge a child-context answer to compare with parent context.</summary>
        public bool CompareContextStrategies { get; set; }

        // Optional overrides of the "Rag" configuration for experiments.
        public int? CandidateK { get; set; }

        public int? RerankCandidateK { get; set; }

        public bool? EnableQueryRewriting { get; set; }

        /// <summary>Expand only when the original question's best vector score is below this (0 = always expand).</summary>
        public float? RewriteBelowVectorScore { get; set; }

        /// <summary>Multi-query variants per question (0 = single rewrite).</summary>
        public int? MultiQueryCount { get; set; }

        public bool? UseKeywordSearch { get; set; }

        public bool? UseParentContext { get; set; }
    }
}
