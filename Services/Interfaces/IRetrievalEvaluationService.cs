using DocumentRAG.Models;

namespace DocumentRAG.Services.Interfaces
{
    public interface IRetrievalEvaluationService
    {

        double CalculatePrecisionAtK(
        List<RetrievedChunk> retrievedChunks,
        string expectedSourceFile,
        List<int> expectedChunkIndexes);

        double CalculateRecallAtK(
            List<RetrievedChunk> retrievedChunks,
            string expectedSourceFile,
            List<int> expectedChunkIndexes);
    }
}
