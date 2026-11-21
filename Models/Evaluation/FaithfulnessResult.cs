namespace DocumentRAG.Models.Evaluation
{
    public class FaithfulnessResult
    {
        public bool? IsFaithful { get; set; }

        public string Reason { get; set; } = string.Empty;
    }
}
