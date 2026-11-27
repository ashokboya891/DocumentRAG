
namespace DocumentRAG.Models.Evaluation
{
    public class EvaluationResult
    {
        public int TestCaseId { get; set; }

        public string Question { get; set; } = string.Empty;

        // Child-only baseline answer
        public string GeneratedAnswer { get; set; } = string.Empty;

        public bool? IsFaithful { get; set; }

        public bool IsAnswerRelevant { get; set; }

        public string FaithfulnessReason { get; set; } = string.Empty;

        public string AnswerRelevanceReason { get; set; } = string.Empty;

        // Parent-context answer
        public string ParentGeneratedAnswer { get; set; } = string.Empty;

        public bool? ParentIsFaithful { get; set; }

        public bool ParentIsAnswerRelevant { get; set; }

        public string ParentFaithfulnessReason { get; set; } = string.Empty;

        public string ParentAnswerRelevanceReason { get; set; } = string.Empty;

        // Retrieval metrics (same retrieved child chunks)
        public List<int> RetrievedChunkIndexes { get; set; } = [];

        public double PrecisionAtK { get; set; }

        public double RecallAtK { get; set; }

        public List<RetrievedChunk> RetrievedChunks { get; set; } = [];

        // Failure analysis
        public FailureAnalysisResult FailureAnalysis { get; set; } = new();

        // Response time
        public double ResponseTimeMilliseconds { get; set; }

    }
}
