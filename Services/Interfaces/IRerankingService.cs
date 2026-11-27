using DocumentRAG.Models;

namespace DocumentRAG.Services.Interfaces
{
    /// <summary>LLM-based (Gemma / Claude) reranker.</summary>
    public interface IRerankingService
    {
        Task<List<RetrievedChunk>> RerankAsync(
            string question,
            List<RetrievedChunk> chunks,
            int topK,
            CancellationToken cancellationToken = default);
    }
}
