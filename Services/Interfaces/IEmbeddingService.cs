namespace DocumentRAG.Services.Interfaces;

public interface IEmbeddingService
{
    Task<float[][]> GenerateEmbeddingsAsync(
        List<string> texts);
}
