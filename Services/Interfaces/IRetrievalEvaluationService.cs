using DocumentRAG.Models;
using DocumentRAG.Models.Evaluation;

namespace DocumentRAG.Services.Interfaces
{
    public record RetrievalMetrics(
        double PrecisionAtK,
        double RecallAtK,
        double HitRateAtK,
        double MrrAtK,
        double NdcgAtK,
        int K);

    public interface IRetrievalEvaluationService
    {
        double CalculatePrecisionAtK(
            List<RetrievedChunk> retrievedChunks,
            List<ExpectedRelevantChunk> expectedRelevantChunks);

        double CalculateRecallAtK(
            List<RetrievedChunk> retrievedChunks,
            List<ExpectedRelevantChunk> expectedRelevantChunks);

        /// <summary>Precision, Recall, Hit Rate, MRR and nDCG at K against (sourceFile, chunkIndex) labels.</summary>
        RetrievalMetrics Calculate(
            List<RetrievedChunk> retrievedChunks,
            List<ExpectedRelevantChunk> expectedRelevantChunks,
            int k);

        /// <summary>Metrics against a test case's labels: evidence quotes when present, otherwise chunk labels.</summary>
        RetrievalMetrics Calculate(
            List<RetrievedChunk> retrievedChunks,
            EvaluationTestCase testCase,
            int k);
    }
}
