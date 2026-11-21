namespace DocumentRAG.Models.Evaluation
{
    public class FailureAnalysisResult
    {

        public bool HasFailure { get; set; }

        public List<FailureFinding> Findings { get; set; } = new();
    }
}
