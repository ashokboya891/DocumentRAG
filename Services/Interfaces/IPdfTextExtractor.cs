namespace DocumentRAG.Services.Interfaces
{
    public interface IPdfTextExtractor
    {
        string ExtractText(Stream pdfStream);
    }
}
