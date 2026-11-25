namespace DocumentRAG.Models
{
    public class CrossEncoderResponse
    {
        public string Model { get; set; } = string.Empty;

        public List<CrossEncoderResult> Results { get; set; } = [];
    }

    public class CrossEncoderResult
    {
        public int Index { get; set; }

        public float Score { get; set; }
    }
}
