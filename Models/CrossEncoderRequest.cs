using System.Text.Json.Serialization;

namespace DocumentRAG.Models
{
    public class CrossEncoderRequest
    {
        [JsonPropertyName("question")]
        public string Question { get; set; } = string.Empty;

        [JsonPropertyName("documents")]
        public List<string> Documents { get; set; } = [];

        /// <summary>Null returns every document's score.</summary>
        [JsonPropertyName("top_k")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? TopK { get; set; }
    }
}
