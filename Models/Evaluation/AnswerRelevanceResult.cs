namespace DocumentRAG.Models.Evaluation
{
    public class AnswerRelevanceResult
    {
        public bool IsRelevant { get; set; }

        public string Reason { get; set; } = string.Empty;
    }
}
