using DocumentRAG.Models;

namespace DocumentRAG.Services.Interfaces
{
    public interface IRerankingService
    {
        Task<List<RetrievedChunk>> RerankAsync( string question, List<RetrievedChunk> chunks, int topK);
    }
}
