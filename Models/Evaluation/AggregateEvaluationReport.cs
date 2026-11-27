namespace DocumentRAG.Models.Evaluation
{
    public class AggregateEvaluationReport
    {
        public int TotalTestCases { get; set; }

        public double AveragePrecisionAtK { get; set; }

        public double AverageRecallAtK { get; set; }

        public List<EvaluationResult> IndividualResults { get; set; } = [];

        public int FaithfulAnswerCount { get; set; }

        public int RelevantAnswerCount { get; set; }

        public int FailureCaseCount { get; set; }

        public double FaithfulnessRate { get; set; }

        public double AnswerRelevanceRate { get; set; }

        public int RetrievalPrecisionWarningCount { get; set; }

        public int RetrievalRecallWarningCount { get; set; }

        public int PassedCaseCount { get; set; }

        public int WarningCaseCount { get; set; }

        public double PassRate { get; set; }

        public double WarningRate { get; set; }

        public double FailureRate { get; set; }

        public int FaithfulnessEvaluatedCount { get; set; }

        // Average response time across all test cases
        public double AverageResponseTimeMilliseconds { get; set; }
    }

}
