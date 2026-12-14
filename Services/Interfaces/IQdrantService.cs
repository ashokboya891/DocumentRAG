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

        /// <summary>Every uploaded document with its number of chunks (for the admin page).</summary>
        Task<List<StoredDocument>> ListDocumentsAsync(CancellationToken cancellationToken = default);

        /// <summary>Deletes every chunk of every document. Returns how many chunks were deleted.</summary>
        Task<int> DeleteAllChunksAsync(CancellationToken cancellationToken = default);

        Task<List<RetrievedChunk>> SearchKeywordChunksAsync(
            string question,
            int topK = 3,
            Guid? documentId = null,
            CancellationToken cancellationToken = default);
    }
}
