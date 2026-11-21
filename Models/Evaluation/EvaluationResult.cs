namespace DocumentRAG.Models.Evaluation
{
    public class EvaluationResult
    {
        public int TestCaseId { get; set; }

        public string Question { get; set; } = string.Empty;

        public string GeneratedAnswer { get; set; } = string.Empty;

        public List<int> RetrievedChunkIndexes { get; set; } = [];

        public double PrecisionAtK { get; set; }

        public double RecallAtK { get; set; }

        public bool? IsFaithful { get; set; }

        public bool IsAnswerRelevant { get; set; }

        public List<RetrievedChunk> RetrievedChunks { get; set; } = [];

        public string FaithfulnessReason { get; set; } = string.Empty;

        public string AnswerRelevanceReason { get; set; } = string.Empty;

        public FailureAnalysisResult FailureAnalysis { get; set; } = new();
    }
}
