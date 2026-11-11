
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
        private readonly IEmbeddingService _embeddingService;
        private readonly IQdrantService _qdrantService;

        public DocumentsController(IPdfTextExtractor pdfTextExtractor, ITextChunker textChunker, IEmbeddingService embeddingService, IQdrantService qdrantService)
        {
            _pdfTextExtractor = pdfTextExtractor;
            _textChunker = textChunker;
            _embeddingService = embeddingService;
            _qdrantService = qdrantService;


        }

        [HttpPost("upload")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Upload(IFormFile file)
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

            var texts = chunks
                .Select(chunk => chunk.Text)
                .ToList();

            var embeddings =
                await _embeddingService.GenerateEmbeddingsAsync(texts);

            var documentId = Guid.NewGuid();

            await _qdrantService.StoreChunksAsync(
                documentId,
                file.FileName,
                texts,
                embeddings);

            return Ok(new
            {
                DocumentId = documentId,
                FileName = file.FileName,
                TotalWords = extractedText.Split(
          (char[]?)null,
          StringSplitOptions.RemoveEmptyEntries).Length,
                TotalChunks = chunks.Count,
                TotalEmbeddings = embeddings.Length,
                EmbeddingDimensions = embeddings
          .Select(x => x.Length)
          .ToList(),
                StoredInQdrant = true
            });
        }
    }
}
