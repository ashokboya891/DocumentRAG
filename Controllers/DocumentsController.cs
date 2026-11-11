
using DocumentRAG.Services;
using DocumentRAG.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace DocumentRAG.Controllers
{
    [Route("[controller]")]
    [ApiController]
    public class DocumentsController : ControllerBase
    {
        private readonly IPdfTextExtractor _pdfTextExtractor;
        private readonly ITextChunker _textChunker;


        public DocumentsController(IPdfTextExtractor pdfTextExtractor, ITextChunker textChunker)
        {
            _pdfTextExtractor = pdfTextExtractor;
            _textChunker = textChunker;

        }

        [HttpPost("upload")]
        [Consumes("multipart/form-data")]
        public IActionResult Upload(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("Please upload a PDF.");

            if (!Path.GetExtension(file.FileName)
                .Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Only PDF files are supported.");
            }

            using var stream = file.OpenReadStream();

            var extractedText = _pdfTextExtractor.ExtractText(stream);

            var chunks = _textChunker.ChunkText(extractedText);

            return Ok(new
            {
                FileName = file.FileName,
                TotalWords = extractedText.Split(
                    (char[]?)null,
                    StringSplitOptions.RemoveEmptyEntries).Length,
                TotalChunks = chunks.Count,
                Chunks = chunks
            });
        }
    }
}
