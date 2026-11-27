using System.Net.Http.Json;
using System.Text.Json.Serialization;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services;

public class OllamaEmbeddingService : IEmbeddingService
{
    private readonly HttpClient _httpClient;
    private readonly string _model;
    private readonly string _keepAlive;

    public OllamaEmbeddingService(
        HttpClient httpClient,
        IOptions<LlmOptions> options)
    {
        _httpClient = httpClient;
        _model = options.Value.Ollama.EmbeddingModel;
        _keepAlive = options.Value.Ollama.KeepAlive;
    }

    public async Task<float[][]> GenerateEmbeddingsAsync(
        List<string> texts)
    {
        if (texts == null || texts.Count == 0)
            return [];

        var request = new
        {
            model = _model,
            input = texts,
            keep_alive = _keepAlive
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
