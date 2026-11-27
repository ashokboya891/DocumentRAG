
using System.Text.Json;
using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class RerankingService : IRerankingService
{
    private readonly IChatCompletionService _chatCompletionService;

    public RerankingService(IChatCompletionService chatCompletionService)
    {
        _chatCompletionService = chatCompletionService;
    }

    public async Task<List<RetrievedChunk>> RerankAsync(
        string question,
        List<RetrievedChunk> chunks,
        int topK)
    {
        if (chunks == null || chunks.Count == 0)
            return [];

        if (topK <= 0)
            return [];

        var chunksJson = JsonSerializer.Serialize(
            chunks.Select((chunk, index) => new
            {
                Index = index,
                chunk.Text
            }));

        var prompt = $$"""
            You are a document relevance evaluator.

            Evaluate how relevant each document chunk is to the question.

            Question:
            {{question}}

            Chunks:
            {{chunksJson}}

            Return ONLY valid JSON in this format:
            {
                "results": [
                    { "index": 0, "score": 0.95 }
                ]
            }

            Scoring rules:
            - Score must be between 0 and 1.
            - 1 means highly relevant.
            - 0 means completely irrelevant.
            - Evaluate relevance to the question, not keyword overlap.
            - Include every chunk exactly once.
            """;

        var response = await _chatCompletionService
            .GenerateCompletionAsync(prompt);

        Console.WriteLine("========== RERANKER RAW RESPONSE ==========");
        Console.WriteLine(response);
        Console.WriteLine("===========================================");

        try
        {
            // Extract JSON if Ollama adds explanatory text.
            var startIndex = response.IndexOf('{');
            var endIndex = response.LastIndexOf('}');

            if (startIndex < 0 || endIndex <= startIndex)
                return FallbackToQdrantRanking(chunks, topK);

            var json = response.Substring(
                startIndex,
                endIndex - startIndex + 1);

            using var document = JsonDocument.Parse(json);

            var results = document.RootElement
                .GetProperty("results")
                .EnumerateArray()
                .Select(item => new
                {
                    Index = item.GetProperty("index").GetInt32(),
                    Score = item.GetProperty("score").GetSingle()
                })
                .ToList();

            // Validate that every chunk has exactly one valid score.
            if (results.Count != chunks.Count ||
               results.Any(x =>
    x.Index < 0 ||
    x.Index >= chunks.Count ||
    !float.IsFinite(x.Score) ||
    x.Score < 0 ||
    x.Score > 1) ||
                results.Select(x => x.Index).Distinct().Count()
                    != chunks.Count)
            {
                Console.WriteLine(
                    "Invalid or incomplete reranker results. Using Qdrant ranking.");

                return FallbackToQdrantRanking(chunks, topK);
            }
            Console.WriteLine(
    $"LLM reranking successful. Scored {results.Count} chunks.");

            var rerankedChunks = results
                .OrderByDescending(x => x.Score)
                .Take(topK)
                .Select(x =>
                {
                    var chunk = chunks[x.Index];
                    chunk.RerankScore = x.Score;
                    return chunk;
                })
                .ToList();

            return rerankedChunks;
        }
        catch (Exception ex) when (
            ex is JsonException ||
            ex is InvalidOperationException ||
            ex is KeyNotFoundException ||
            ex is FormatException)
        {
            Console.WriteLine(
                $"Reranking failed: {ex.Message}");

            Console.WriteLine(
                "Falling back to original Qdrant ranking.");

            return FallbackToQdrantRanking(chunks, topK);
        }
    }

    private static List<RetrievedChunk> FallbackToQdrantRanking(
        List<RetrievedChunk> chunks,
        int topK)
    {
        return chunks
            .OrderByDescending(x => x.Score)
            .Take(topK)
            .ToList();
    }
}
