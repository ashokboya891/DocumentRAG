using DocumentRAG.Services.Interfaces;
using System.Text;
using UglyToad.PdfPig;

namespace DocumentRAG.Services
{
    public class PdfTextExtractor: IPdfTextExtractor
    {
        public async Task<string> ExtractTextAsync(Stream pdfStream)
        {
            using var document = PdfDocument.Open(pdfStream);

            var extractedText = new StringBuilder();

            foreach (var page in document.GetPages())
            {
                extractedText.AppendLine(page.Text);
            }

            return await Task.FromResult(string.Empty);
        }
    }
}
