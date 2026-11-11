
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
        private readonly IDocumentHashService _documentHashService;

        public DocumentsController(
            IPdfTextExtractor pdfTextExtractor,
            ITextChunker textChunker,
            IEmbeddingService embeddingService,
            IQdrantService qdrantService,
            IDocumentHashService documentHashService)
        {
            _pdfTextExtractor = pdfTextExtractor;
            _textChunker = textChunker;
            _embeddingService = embeddingService;
            _qdrantService = qdrantService;
            _documentHashService = documentHashService;
        }

        [HttpPost("upload")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Upload(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("Please upload a PDF.");

            if (!Path.GetExtension(file.FileName)
                .Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                return BadRequest("Only PDF files are supported.");

            string documentHash;

            using (var hashStream = file.OpenReadStream())
            {
                documentHash = await _documentHashService
                    .CalculateHashAsync(hashStream);
            }

            // Check whether this exact PDF already exists.
            var exists = await _qdrantService.DocumentExistsAsync(documentHash);

            if (exists)
            {
                return Ok(new
                {
                    Message = "Document already exists.",
                    DocumentHash = documentHash,
                    StoredInQdrant = false
                });
            }

            using var pdfStream = file.OpenReadStream();

            var extractedText = _pdfTextExtractor.ExtractText(pdfStream);

            if (string.IsNullOrWhiteSpace(extractedText))
                return BadRequest("No readable text found.");

            var chunks = _textChunker.ChunkText(extractedText);

            var texts = chunks.Select(x => x.Text).ToList();

            var embeddings =
                await _embeddingService.GenerateEmbeddingsAsync(texts);

            var documentId = Guid.NewGuid();

            await _qdrantService.StoreChunksAsync(
                documentId,
                documentHash,
                file.FileName,
                texts,
                embeddings);

            return Ok(new
            {
                DocumentId = documentId,
                DocumentHash = documentHash,
                FileName = file.FileName,
                TotalChunks = chunks.Count,
                TotalEmbeddings = embeddings.Length,
                StoredInQdrant = true
            });
        }
    }
}
