using System.Net.Http.Json;
using System.Text.Json.Serialization;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class OllamaEmbeddingService : IEmbeddingService
{
    private readonly HttpClient _httpClient;

    public OllamaEmbeddingService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<float[][]> GenerateEmbeddingsAsync(
        List<string> texts)
    {
        if (texts == null || texts.Count == 0)
            return [];

        var request = new
        {
            model = "all-minilm:latest",
            input = texts
        };

        var response = await _httpClient.PostAsJsonAsync(
            "api/embed",
            request);

        response.EnsureSuccessStatusCode();

        var result = await response.Content
            .ReadFromJsonAsync<EmbeddingResponse>();

        if (result?.Embeddings == null)
            throw new InvalidOperationException(
                "Ollama returned no embeddings.");

        return result.Embeddings;
    }

    private class EmbeddingResponse
    {
        [JsonPropertyName("embeddings")]
        public float[][] Embeddings { get; set; } = [];
    }
}
