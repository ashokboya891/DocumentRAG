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
        int topK,
        CancellationToken cancellationToken = default)
    {
        if (chunks == null || chunks.Count == 0 || topK <= 0)
            return [];

        var request = new CrossEncoderRequest
        {
            Question = question,
            Documents = chunks.Select(chunk => chunk.Text).ToList(),
            // Score every candidate; selection happens here so the C# side controls topK.
            TopK = chunks.Count
        };

        var response = await _httpClient.PostAsJsonAsync("rerank", request, cancellationToken);

        response.EnsureSuccessStatusCode();

        var result = await response.Content
            .ReadFromJsonAsync<CrossEncoderResponse>(cancellationToken);

        if (result?.Results == null || result.Results.Count == 0)
            throw new InvalidOperationException("Cross-Encoder returned no ranking results.");

        if (result.Results.Any(x =>
                x.Index < 0 ||
                x.Index >= chunks.Count ||
                !float.IsFinite(x.Score)) ||
            result.Results.Select(x => x.Index).Distinct().Count() != result.Results.Count)
        {
            throw new InvalidOperationException("Cross-Encoder returned invalid ranking results.");
        }

        var reranked = result.Results
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Index)
            .Take(topK)
            .Select(x =>
            {
                // Clone: never mutate the shared candidate list.
                var chunk = chunks[x.Index].Clone();
                chunk.RerankScore = x.Score;
                return chunk;
            })
            .ToList();

        _logger.LogInformation(
            "Cross-Encoder ({Model}) scored {InputCount} chunks in {Ms} ms; top score {Top:F3}.",
            result.Model,
            chunks.Count,
            result.ElapsedMs,
            reranked.FirstOrDefault()?.RerankScore ?? 0);

        return reranked;
    }

    public async Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync("health", cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }
}
