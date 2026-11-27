namespace DocumentRAG.Models.Evaluation
{
    public class AggregateEvaluationReport
    {
        public DateTimeOffset RunAt { get; set; } = DateTimeOffset.UtcNow;

        public int TotalTestCases { get; set; }

        public string GeneratorProvider { get; set; } = string.Empty;

        public string JudgeProvider { get; set; } = string.Empty;

        /// <summary>Effective retrieval settings for this run (for reproducibility).</summary>
        public Dictionary<string, object?> Settings { get; set; } = [];

        /// <summary>One row per reranking mode, best first by (Recall, MRR).</summary>
        public List<ModeSummary> Summaries { get; set; } = [];

        public string? BestRetrievalMode { get; set; }

        /// <summary>Candidate retrieval latency shared by all modes.</summary>
        public LatencyStats CandidateRetrievalLatency { get; set; } = new();

        public List<EvaluationResult> IndividualResults { get; set; } = [];
    }

    public class ModeSummary
    {
        public string RerankingMode { get; set; } = string.Empty;

        public int TestCases { get; set; }

        public int AnswerableCases { get; set; }

        public int UnanswerableCases { get; set; }

        public int RerankFallbackCount { get; set; }

        // Retrieval (answerable cases only)
        public double AveragePrecisionAtK { get; set; }

        public double AverageRecallAtK { get; set; }

        public double HitRateAtK { get; set; }

        public double MeanReciprocalRank { get; set; }

        public double AverageNdcgAtK { get; set; }

        public double AverageCandidateRecall { get; set; }

        // Answer quality (null in retrieval-only runs)
        public int FaithfulnessEvaluatedCount { get; set; }

        public double? FaithfulnessRate { get; set; }

        public double? AverageFaithfulnessScore { get; set; }

        public double? AnswerRelevanceRate { get; set; }

        public double? AnswerCorrectnessRate { get; set; }

        /// <summary>Answerable questions answered with "not found" (lower is better).</summary>
        public double? AbstentionRate { get; set; }

        /// <summary>Unanswerable questions correctly answered with "not found" (higher is better).</summary>
        public double? CorrectAbstentionRate { get; set; }

        // Alternate (child) context, when compared
        public double? ChildContextFaithfulnessRate { get; set; }

        public double? ChildContextAnswerRelevanceRate { get; set; }

        public double? ChildContextAnswerCorrectnessRate { get; set; }

        // Latency
        public LatencyStats ResponseLatency { get; set; } = new();

        public LatencyStats RerankLatency { get; set; } = new();

        public LatencyStats GenerationLatency { get; set; } = new();

        // Failure analysis
        public int PassedCaseCount { get; set; }

        public int WarningCaseCount { get; set; }

        public int FailureCaseCount { get; set; }

        public double PassRate { get; set; }
    }

    public class LatencyStats
    {
        public double AverageMs { get; set; }

        public double P50Ms { get; set; }

        public double P95Ms { get; set; }

        public double MaxMs { get; set; }

        public static LatencyStats From(IEnumerable<double> values)
        {
            var sorted = values.Where(double.IsFinite).OrderBy(v => v).ToArray();

            if (sorted.Length == 0)
                return new LatencyStats();

            return new LatencyStats
            {
                AverageMs = Math.Round(sorted.Average(), 1),
                P50Ms = Math.Round(Percentile(sorted, 0.50), 1),
                P95Ms = Math.Round(Percentile(sorted, 0.95), 1),
                MaxMs = Math.Round(sorted[^1], 1)
            };
        }

        // Linear interpolation between closest ranks.
        private static double Percentile(double[] sorted, double p)
        {
            if (sorted.Length == 1)
                return sorted[0];

            var position = p * (sorted.Length - 1);
            var lower = (int)Math.Floor(position);
            var upper = (int)Math.Ceiling(position);

            return sorted[lower] + (sorted[upper] - sorted[lower]) * (position - lower);
        }
    }
}
