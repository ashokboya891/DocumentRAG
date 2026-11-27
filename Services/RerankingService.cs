using System.Text;
using System.Text.Json;
using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

/// <summary>
/// LLM (Gemma 3 by default) pointwise reranker.
///
/// Improvements over the original single-prompt version:
///  * Scores candidates in small batches. A 4B model degrades badly when asked to score
///    10+ passages in one JSON array, and num_predict could truncate the JSON.
///  * Uses an integer 0-10 rubric, which small models follow far more consistently than 0.00-1.00.
///  * Accepts partial results: a missing or malformed score only affects that chunk
///    (it keeps its retrieval order), instead of discarding the whole rerank.
///  * Never mutates the caller's chunks, so strategies can be compared on the same candidates.
/// </summary>
public class RerankingService : IRerankingService
{
    private const int BatchSize = 5;
    private const int MaxWordsPerChunk = 220;

    private readonly IChatCompletionService _chatCompletionService;
    private readonly ILogger<RerankingService> _logger;

    public RerankingService(
        IChatCompletionService chatCompletionService,
        ILogger<RerankingService> logger)
    {
        _chatCompletionService = chatCompletionService;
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

        var candidates = chunks.Select(c => c.Clone()).ToList();
        var scores = new float?[candidates.Count];

        var batches = Enumerable.Range(0, candidates.Count).Chunk(BatchSize).ToList();

        // Batches are independent; run them concurrently (Ollama queues them server-side).
        var batchResults = await Task.WhenAll(batches.Select(batch =>
            ScoreBatchAsync(question, candidates, batch, cancellationToken)));

        foreach (var result in batchResults)
        {
            foreach (var (index, score) in result)
                scores[index] = score;
        }

        var scored = scores.Count(s => s.HasValue);

        if (scored == 0)
        {
            throw new InvalidOperationException(
                "LLM reranker returned no usable scores.");
        }

        if (scored < candidates.Count)
        {
            _logger.LogWarning(
                "LLM reranker scored {Scored}/{Total} chunks; unscored chunks keep retrieval order.",
                scored,
                candidates.Count);
        }

        for (var i = 0; i < candidates.Count; i++)
        {
            // Unscored chunks get a neutral score so they neither jump to the top nor vanish.
            candidates[i].RerankScore = scores[i] ?? 0.5f;
        }

        return candidates
            .Select((chunk, retrievalRank) => (chunk, retrievalRank))
            .OrderByDescending(x => x.chunk.RerankScore)
            .ThenBy(x => x.retrievalRank)
            .Take(topK)
            .Select(x => x.chunk)
            .ToList();
    }

    private async Task<List<(int Index, float Score)>> ScoreBatchAsync(
        string question,
        List<RetrievedChunk> candidates,
        int[] batch,
        CancellationToken cancellationToken)
    {
        var passages = new StringBuilder();

        for (var local = 0; local < batch.Length; local++)
        {
            passages.Append("Passage ").Append(local).AppendLine(":");
            passages.AppendLine(Truncate(candidates[batch[local]].Text, MaxWordsPerChunk));
            passages.AppendLine();
        }

        var prompt = $$"""
            You are grading search results for a question-answering system.

            Question:
            {{question}}

            {{passages}}
            For EACH passage, give an integer relevance score from 0 to 10:
            10 = directly and fully answers the question
            7  = contains most of the answer
            4  = related topic but does not answer the question
            0  = unrelated

            Judge meaning, not shared keywords.

            Return ONLY this JSON, with one entry per passage ({{batch.Length}} entries):
            {"scores": [{"passage": 0, "score": 7}]}
            """;

        try
        {
            var response = await _chatCompletionService.GenerateCompletionAsync(
                prompt,
                CompletionOptions.Json(maxTokens: 40 * batch.Length + 60),
                cancellationToken);

            return ParseScores(response, batch);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "LLM rerank batch failed; batch keeps retrieval order.");
            return [];
        }
    }

    private static List<(int Index, float Score)> ParseScores(string response, int[] batch)
    {
        var results = new List<(int, float)>();

        var json = JsonExtraction.ExtractObject(response);

        if (json == null)
            return results;

        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("scores", out var array) ||
            array.ValueKind != JsonValueKind.Array)
        {
            return results;
        }

        var seen = new HashSet<int>();

        foreach (var item in array.EnumerateArray())
        {
            if (!TryGetInt(item, "passage", out var local) &&
                !TryGetInt(item, "index", out local))
                continue;

            if (!item.TryGetProperty("score", out var scoreElement) ||
                !scoreElement.TryGetDouble(out var raw))
                continue;

            if (local < 0 || local >= batch.Length || !seen.Add(local) || !double.IsFinite(raw))
                continue;

            // Accept either 0-10 or 0-1 answers; normalize to 0-1.
            var normalized = raw > 1 ? raw / 10.0 : raw;

            results.Add((batch[local], (float)Math.Clamp(normalized, 0, 1)));
        }

        return results;
    }

    private static bool TryGetInt(JsonElement item, string name, out int value)
    {
        value = -1;
        return item.TryGetProperty(name, out var element) && element.TryGetInt32(out value);
    }

    private static string Truncate(string text, int maxWords)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length <= maxWords ? text : string.Join(' ', words.Take(maxWords)) + " ...";
    }
}
