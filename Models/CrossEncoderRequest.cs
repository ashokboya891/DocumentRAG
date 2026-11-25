using System.Text.Json.Serialization;

namespace DocumentRAG.Models
{
    public class CrossEncoderRequest
    {

        [JsonPropertyName("question")]
        public string Question { get; set; } = string.Empty;

        [JsonPropertyName("documents")]
        public List<string> Documents { get; set; } = [];

        [JsonPropertyName("top_k")]
        public int TopK { get; set; } = 3;

    }
}
