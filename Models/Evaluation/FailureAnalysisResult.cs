namespace DocumentRAG.Models.Evaluation
{
    public class FailureAnalysisResult
    {

        public bool HasFailure { get; set; }

        public bool HasWarning { get; set; }

        public string Status { get; set; } = "Passed";

        public List<FailureFinding> Findings { get; set; } = new();
    }
}
