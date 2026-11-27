using DocumentRAG.Models;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

/// <summary>
/// Retrieval metrics against labelled ground truth. Duplicate retrieved chunks are
/// counted once, so a chunk returned by several retrievers cannot inflate precision.
///
/// Two label types are supported:
///  - Evidence quotes (preferred): a chunk is relevant when it contains a quote.
///    Recall = share of quotes found in the top K. Survives re-chunking.
///  - Legacy (sourceFile, chunkIndex) pairs.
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
        EvaluationTestCase testCase,
        int k)
        => testCase.ExpectedEvidence.Count > 0
            ? CalculateWithEvidence(retrievedChunks, testCase.ExpectedEvidence, k)
            : Calculate(retrievedChunks, testCase.ExpectedRelevantChunks, k);

    public RetrievalMetrics Calculate(
        List<RetrievedChunk> retrievedChunks,
        List<ExpectedRelevantChunk> expectedRelevantChunks,
        int k)
    {
        if (k <= 0 || expectedRelevantChunks.Count == 0)
            return Empty(k);

        var expected = expectedRelevantChunks
            .Select(e => Key(e.SourceFile, e.ChunkIndex))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var topK = retrievedChunks
            .Select(r => Key(r.FileName, r.ChunkIndex))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(k)
            .ToList();

        if (topK.Count == 0)
            return Empty(k);

        var relevance = topK.Select(expected.Contains).ToList();
        var recall = (double)relevance.Count(r => r) / expected.Count;

        return Build(relevance, recall, expected.Count, k);
    }

    public static RetrievalMetrics CalculateWithEvidence(
        List<RetrievedChunk> retrievedChunks,
        List<ExpectedEvidence> evidence,
        int k)
    {
        if (k <= 0 || evidence.Count == 0)
            return Empty(k);

        var topK = retrievedChunks
            .DistinctBy(r => Key(r.FileName, r.ChunkIndex), StringComparer.OrdinalIgnoreCase)
            .Take(k)
            .ToList();

        if (topK.Count == 0)
            return Empty(k);

        var normalizedEvidence = evidence
            .Select(e => (e.SourceFile, Text: EvidenceMatcher.Normalize(e.Text)))
            .ToList();

        // Which evidence quotes each retrieved chunk contains.
        var matches = topK
            .Select(chunk =>
            {
                var text = EvidenceMatcher.Normalize(chunk.Text);

                return normalizedEvidence
                    .Select((e, i) => (e, i))
                    .Where(x => EvidenceMatcher.SameFile(x.e.SourceFile, chunk.FileName) && text.Contains(x.e.Text, StringComparison.Ordinal))
                    .Select(x => x.i)
                    .ToList();
            })
            .ToList();

        var relevance = matches.Select(m => m.Count > 0).ToList();
        var covered = matches.SelectMany(m => m).Distinct().Count();
        var recall = (double)covered / evidence.Count;

        return Build(relevance, recall, evidence.Count, k);
    }

    private static RetrievalMetrics Build(List<bool> relevance, double recall, int expectedCount, int k)
    {
        var hits = relevance.Count(r => r);

        // Precision@K over the chunks actually returned (<= K), matching the original definition.
        var precision = (double)hits / relevance.Count;
        var hitRate = hits > 0 ? 1.0 : 0.0;

        var firstHit = relevance.IndexOf(true);
        var mrr = firstHit >= 0 ? 1.0 / (firstHit + 1) : 0.0;

        // Binary-relevance nDCG@K. With evidence labels a quote can sit in two overlapping
        // chunks, so DCG can exceed the ideal; cap at 1.
        var dcg = relevance
            .Select((isRelevant, i) => isRelevant ? 1.0 / Math.Log2(i + 2) : 0.0)
            .Sum();

        var idealHits = Math.Min(expectedCount, k);
        var idcg = Enumerable.Range(0, idealHits).Sum(i => 1.0 / Math.Log2(i + 2));
        var ndcg = idcg > 0 ? Math.Min(1.0, dcg / idcg) : 0.0;

        return new RetrievalMetrics(
            Math.Round(precision, 4),
            Math.Round(recall, 4),
            hitRate,
            Math.Round(mrr, 4),
            Math.Round(ndcg, 4),
            k);
    }

    private static RetrievalMetrics Empty(int k) => new(0, 0, 0, 0, 0, k);

    private static string Key(string file, int chunkIndex) => $"{file}#{chunkIndex}";
}

/// <summary>Matches evidence quotes against chunk text, ignoring case, punctuation and whitespace.</summary>
public static class EvidenceMatcher
{
    /// <summary>Lowercase word tokens joined by single spaces, with a leading/trailing space for whole-word matching.</summary>
    public static string Normalize(string text) =>
        " " + string.Join(' ', TextTokenizer.Tokenize(text)) + " ";

    public static bool SameFile(string? expected, string actual) =>
        string.IsNullOrWhiteSpace(expected) || string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);

    public static bool Contains(string chunkText, string evidence) =>
        Normalize(chunkText).Contains(Normalize(evidence), StringComparison.Ordinal);
}
