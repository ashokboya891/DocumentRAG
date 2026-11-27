using DocumentRAG.Models;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

/// <summary>
/// Retrieval metrics against labelled (sourceFile, chunkIndex) ground truth.
/// Duplicate retrieved chunks are counted once, so a chunk returned by several
/// retrievers cannot inflate precision.
/// </summary>
public class RetrievalEvaluationService : IRetrievalEvaluationService
{
    public double CalculatePrecisionAtK(
        List<RetrievedChunk> retrievedChunks,
        List<ExpectedRelevantChunk> expectedRelevantChunks)
        => Calculate(retrievedChunks, expectedRelevantChunks, retrievedChunks.Count).PrecisionAtK;

    public double CalculateRecallAtK(
        List<RetrievedChunk> retrievedChunks,
        List<ExpectedRelevantChunk> expectedRelevantChunks)
        => Calculate(retrievedChunks, expectedRelevantChunks, retrievedChunks.Count).RecallAtK;

    public RetrievalMetrics Calculate(
        List<RetrievedChunk> retrievedChunks,
        List<ExpectedRelevantChunk> expectedRelevantChunks,
        int k)
    {
        if (k <= 0 || expectedRelevantChunks.Count == 0)
            return new RetrievalMetrics(0, 0, 0, 0, 0, k);

        var expected = expectedRelevantChunks
            .Select(e => Key(e.SourceFile, e.ChunkIndex))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var topK = retrievedChunks
            .Select(r => Key(r.FileName, r.ChunkIndex))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(k)
            .ToList();

        if (topK.Count == 0)
            return new RetrievalMetrics(0, 0, 0, 0, 0, k);

        var relevance = topK.Select(expected.Contains).ToList();
        var hits = relevance.Count(r => r);

        // Precision@K over the chunks actually returned (<= K), matching the original definition.
        var precision = (double)hits / topK.Count;
        var recall = (double)hits / expected.Count;
        var hitRate = hits > 0 ? 1.0 : 0.0;

        var firstHit = relevance.IndexOf(true);
        var mrr = firstHit >= 0 ? 1.0 / (firstHit + 1) : 0.0;

        // Binary-relevance nDCG@K.
        var dcg = relevance
            .Select((isRelevant, i) => isRelevant ? 1.0 / Math.Log2(i + 2) : 0.0)
            .Sum();

        var idealHits = Math.Min(expected.Count, k);
        var idcg = Enumerable.Range(0, idealHits).Sum(i => 1.0 / Math.Log2(i + 2));
        var ndcg = idcg > 0 ? dcg / idcg : 0.0;

        return new RetrievalMetrics(
            Math.Round(precision, 4),
            Math.Round(recall, 4),
            hitRate,
            Math.Round(mrr, 4),
            Math.Round(ndcg, 4),
            k);
    }

    private static string Key(string file, int chunkIndex) => $"{file}#{chunkIndex}";
}
