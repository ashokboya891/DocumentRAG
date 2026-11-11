namespace DocumentRAG.Services.Interfaces
{
    public interface IQdrantService
    {
        Task StoreChunksAsync(
    Guid documentId,
    string fileName,
    List<string> chunks,
    float[][] embeddings);
    }
}
