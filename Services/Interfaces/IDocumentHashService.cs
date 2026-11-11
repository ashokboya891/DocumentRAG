namespace DocumentRAG.Services.Interfaces
{
    public interface IDocumentHashService
    {
        Task<string> CalculateHashAsync(Stream fileStream);
    }
}
