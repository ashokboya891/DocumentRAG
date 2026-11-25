
using System.Net.Http.Json;
using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class CrossEncoderService : ICrossEncoderService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<CrossEncoderService> _logger;

    public CrossEncoderService(
        HttpClient httpClient,
        ILogger<CrossEncoderService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<List<RetrievedChunk>> RerankAsync(
        string question,
        List<RetrievedChunk> chunks,
        int topK)
    {
        if (chunks == null || chunks.Count == 0 || topK <= 0)
            return [];

        var request = new CrossEncoderRequest
        {
            Question = question,
            Documents = chunks.Select(chunk => chunk.Text).ToList(),
            TopK = Math.Min(topK, chunks.Count)
        };

        var response = await _httpClient.PostAsJsonAsync(
            "rerank",
            request);

        response.EnsureSuccessStatusCode();

        var result = await response.Content
            .ReadFromJsonAsync<CrossEncoderResponse>();

        if (result?.Results == null || result.Results.Count == 0)
        {
            throw new InvalidOperationException(
                "Cross-Encoder returned no ranking results.");
        }

        // Validate returned indexes and scores.
        if (result.Results.Any(x =>
                x.Index < 0 ||
                x.Index >= chunks.Count ||
                !float.IsFinite(x.Score)) ||
            result.Results.Select(x => x.Index).Distinct().Count()
                != result.Results.Count)
        {
            throw new InvalidOperationException(
                "Cross-Encoder returned invalid ranking results.");
        }

        var rerankedChunks = result.Results
            .OrderByDescending(x => x.Score)
            .Select(x =>
            {
                var chunk = chunks[x.Index];

                chunk.RerankScore = x.Score;

                return chunk;
            })
            .ToList();

        _logger.LogInformation(
            "Cross-Encoder reranked {InputCount} chunks and returned {OutputCount} chunks.",
            chunks.Count,
            rerankedChunks.Count);

        return rerankedChunks;
    }
}
