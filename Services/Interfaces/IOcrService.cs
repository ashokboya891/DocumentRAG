namespace DocumentRAG.Services.Interfaces
{
    public interface IOcrService
    {
        Task<string> ExtractTextFromImageAsync(string imagePath);
        Task<string> ExtractTextFromPdfAsync(Stream pdfStream);
    }
}
