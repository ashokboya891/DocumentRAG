namespace DocumentRAG.Services.Interfaces
{
    public interface IQdrantService
    {
        Task<bool> DocumentExistsAsync(string documentHash);


        Task StoreChunksAsync(
            Guid documentId,
            string documentHash,
            string fileName,
            List<string> chunks,
            float[][] embeddings);
    }
}
