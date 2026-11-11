
using DocumentRAG.Models;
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
        private readonly IChatCompletionService _chatCompletionService;

        public DocumentsController(
            IPdfTextExtractor pdfTextExtractor,
            ITextChunker textChunker,
            IEmbeddingService embeddingService,
            IQdrantService qdrantService,
            IDocumentHashService documentHashService,
            IChatCompletionService chatCompletionService)
        {
            _pdfTextExtractor = pdfTextExtractor;
            _textChunker = textChunker;
            _embeddingService = embeddingService;
            _qdrantService = qdrantService;
            _documentHashService = documentHashService;
            _chatCompletionService = chatCompletionService;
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

        [HttpPost("search")]
        public async Task<IActionResult> Search([FromBody] SearchRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Question))
                return BadRequest("Please provide a question.");

            // 1. Generate embedding for the question
            var embeddings = await _embeddingService.GenerateEmbeddingsAsync(
                new List<string> { request.Question });

            var queryEmbedding = embeddings[0];

            // 2. Retrieve relevant chunks from Qdrant
            var relevantChunks = await _qdrantService.SearchSimilarChunksAsync(
                queryEmbedding,
                topK: 3);

            if (relevantChunks.Count == 0)
            {
                return Ok(new
                {
                    Question = request.Question,
                    Answer = "I could not find relevant information in the uploaded documents.",
                    Sources = new List<object>()
                });
            }

            // 3. Generate answer using retrieved context
            var answer = await _chatCompletionService.GenerateAnswerAsync(
                request.Question,
                relevantChunks);

            // 4. Return answer and source information
            return Ok(new
            {
                Question = request.Question,
                Answer = answer,
                Sources = relevantChunks.Select(chunk => new
                {
                    chunk.FileName,
                    chunk.ChunkIndex,
                    chunk.Score
                })
            });
        }
    }
}
