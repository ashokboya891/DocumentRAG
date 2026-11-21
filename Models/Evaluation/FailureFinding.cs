namespace DocumentRAG.Models.Evaluation
{
    public class FailureFinding
    {
        public string Category { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public string Recommendation { get; set; } = string.Empty;

        public string Severity { get; set; } = "Warning";

    }
}
