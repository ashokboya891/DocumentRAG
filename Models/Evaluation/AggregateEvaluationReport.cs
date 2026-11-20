namespace DocumentRAG.Models.Evaluation
{
    public class AggregateEvaluationReport
    {
        public int TotalTestCases { get; set; }

        public double AveragePrecisionAtK { get; set; }

        public double AverageRecallAtK { get; set; }

        public List<EvaluationResult> IndividualResults { get; set; } = [];
    }
}
