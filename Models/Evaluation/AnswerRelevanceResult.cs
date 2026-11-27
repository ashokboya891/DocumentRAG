namespace DocumentRAG.Models.Evaluation
{
    public class AnswerRelevanceResult
    {
        /// <summary>Null when the judge response could not be parsed.</summary>
        public bool? IsRelevant { get; set; }

        /// <summary>Agreement with the expected answer; null when no expected answer or unparseable.</summary>
        public bool? IsCorrect { get; set; }

        public string Reason { get; set; } = string.Empty;
    }
}
