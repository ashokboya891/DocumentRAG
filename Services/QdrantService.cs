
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

    public async Task StoreChunksAsync(
        Guid documentId,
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
                fileName,
                chunkIndex = index,
                text = chunk
            }
        }).ToArray();

        var request = new
        {
            points
        };

        var response = await _httpClient.PutAsJsonAsync(
            "collections/documents/points?wait=true",
            request);

        response.EnsureSuccessStatusCode();
    }
}
