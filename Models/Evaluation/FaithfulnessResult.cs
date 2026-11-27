namespace DocumentRAG.Models.Evaluation
{
    public class FaithfulnessResult
    {
        public bool? IsFaithful { get; set; }

        /// <summary>Supported claims / total claims (0-1); null when not evaluated.</summary>
        public double? Score { get; set; }

        public List<string> UnsupportedClaims { get; set; } = [];

        public string Reason { get; set; } = string.Empty;
    }
}
