using DocumentRAG.Models;

namespace DocumentRAG.Services.Interfaces
{
    public interface IQdrantService
    {
        Task<bool> DocumentExistsAsync(string documentHash);

        Task StoreChunksAsync(
            Guid documentId,
            string documentHash,
            string fileName,
            List<DocumentChunk> chunks,
            float[][] embeddings);

        Task<List<RetrievedChunk>> SearchSimilarChunksAsync(
            float[] queryEmbedding,
            int topK = 3,
            Guid? documentId = null,
            float? minimumSimilarityScore = null,
            CancellationToken cancellationToken = default);

        Task DeleteDocumentChunksAsync(Guid documentId);

        Task<Guid?> GetDocumentIdByFileNameAsync(string fileName);

        Task<List<RetrievedChunk>> GetAllChunksAsync(CancellationToken cancellationToken = default);

        Task<List<RetrievedChunk>> SearchKeywordChunksAsync(
            string question,
            int topK = 3,
            Guid? documentId = null,
            CancellationToken cancellationToken = default);
    }
}
