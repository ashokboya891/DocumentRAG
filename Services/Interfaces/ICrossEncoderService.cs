using DocumentRAG.Models;

namespace DocumentRAG.Services.Interfaces
{
    /// <summary>Hugging Face Cross-Encoder reranker served by the Python FastAPI service.</summary>
    public interface ICrossEncoderService
    {
        Task<List<RetrievedChunk>> RerankAsync(
            string question,
            List<RetrievedChunk> chunks,
            int topK,
            CancellationToken cancellationToken = default);

        Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default);
    }
}
