
using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class RetrievalEvaluationService : IRetrievalEvaluationService
{
    public double CalculatePrecisionAtK(
        List<RetrievedChunk> retrievedChunks,
        string expectedSourceFile,
        List<int> expectedChunkIndexes)
    {
        if (retrievedChunks.Count == 0)
            return 0;

        int relevantRetrieved = retrievedChunks.Count(chunk =>
            string.Equals(
                chunk.FileName,
                expectedSourceFile,
                StringComparison.OrdinalIgnoreCase)
            && expectedChunkIndexes.Contains(chunk.ChunkIndex));

        return (double)relevantRetrieved / retrievedChunks.Count;
    }

    public double CalculateRecallAtK(
        List<RetrievedChunk> retrievedChunks,
        string expectedSourceFile,
        List<int> expectedChunkIndexes)
    {
        if (expectedChunkIndexes.Count == 0)
            return 0;

        int relevantRetrieved = retrievedChunks
            .Where(chunk =>
                string.Equals(
                    chunk.FileName,
                    expectedSourceFile,
                    StringComparison.OrdinalIgnoreCase))
            .Select(chunk => chunk.ChunkIndex)
            .Intersect(expectedChunkIndexes)
            .Count();

        return (double)relevantRetrieved / expectedChunkIndexes.Count;
    }
}
