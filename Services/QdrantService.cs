using System.Net.Http.Json;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class QdrantService : IQdrantService
{
    private readonly HttpClient _httpClient;

    public QdrantService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<bool> DocumentExistsAsync(string documentHash)
    {
        var request = new
        {
            filter = new
            {
                must = new[]
                {
                    new
                    {
                        key = "documentHash",
                        match = new { value = documentHash }
                    }
                }
            },
            limit = 1,
            with_payload = false,
            with_vector = false
        };

        var response = await _httpClient.PostAsJsonAsync(
            "collections/documents/points/scroll",
            request);

        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<ScrollResponse>();

        return result?.Result?.Points?.Count > 0;
    }

    public async Task StoreChunksAsync(
        Guid documentId,
        string documentHash,
        string fileName,
        List<string> chunks,
        float[][] embeddings)
    {
        if (chunks.Count != embeddings.Length)
            throw new ArgumentException(
                "Chunk count and embedding count must match.");

        var points = chunks.Select((chunk, index) => new
        {
            id = Guid.NewGuid(),
            vector = embeddings[index],
            payload = new
            {
                documentId = documentId.ToString(),
                documentHash,
                fileName,
                chunkIndex = index,
                text = chunk
            }
        }).ToArray();

        var request = new { points };

        var response = await _httpClient.PutAsJsonAsync(
            "collections/documents/points?wait=true",
            request);

        response.EnsureSuccessStatusCode();
    }

    private class ScrollResponse
    {
        public ScrollResult? Result { get; set; }
    }

    private class ScrollResult
    {
        public List<object>? Points { get; set; }
    }
}