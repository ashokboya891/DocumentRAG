using System.Text.Json.Serialization;

namespace DocumentRAG.Models
{
    public class CrossEncoderResponse
    {
        public string Model { get; set; } = string.Empty;

        [JsonPropertyName("elapsed_ms")]
        public double ElapsedMs { get; set; }

        public List<CrossEncoderResult> Results { get; set; } = [];
    }

    public class CrossEncoderResult
    {
        public int Index { get; set; }

        /// <summary>Sigmoid-normalized relevance (0-1), comparable across queries.</summary>
        public float Score { get; set; }

        /// <summary>Raw model logit.</summary>
        public float Logit { get; set; }
    }
}
