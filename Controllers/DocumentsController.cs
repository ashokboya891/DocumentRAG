
using System.Diagnostics;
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
        private readonly ILogger<DocumentsController> _logger;
        private readonly IOcrService _ocrService;
        private readonly IQueryRewritingService _queryRewritingService;

        public DocumentsController(
            IPdfTextExtractor pdfTextExtractor,
            ITextChunker textChunker,
            IEmbeddingService embeddingService,
            IQdrantService qdrantService,
            IDocumentHashService documentHashService,
            IChatCompletionService chatCompletionService,
            ILogger<DocumentsController> logger,
            IOcrService ocrService,
            IQueryRewritingService queryRewritingService)
        {
            _pdfTextExtractor = pdfTextExtractor;
            _textChunker = textChunker;
            _embeddingService = embeddingService;
            _qdrantService = qdrantService;
            _documentHashService = documentHashService;
            _chatCompletionService = chatCompletionService;
            _logger = logger;
            _ocrService = ocrService;
            _queryRewritingService = queryRewritingService;
        }

        [HttpPost("ocr-test")]
        public async Task<IActionResult> TestOcr(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("Please upload an image.");

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            if (extension is not ".jpg" and not ".jpeg" and not ".png")
                return BadRequest("Only JPG and PNG files are supported.");

            var tempPath = Path.Combine(
                Path.GetTempPath(),
                $"{Guid.NewGuid()}{extension}");

            try
            {
                await using (var stream = System.IO.File.Create(tempPath))
                {
                    await file.CopyToAsync(stream);
                }

                var extractedText =
                    await _ocrService.ExtractTextFromImageAsync(tempPath);

                return Ok(new
                {
                    fileName = file.FileName,
                    extractedText
                });
            }
            finally
            {
                if (System.IO.File.Exists(tempPath))
                    System.IO.File.Delete(tempPath);
            }
        }

        //[HttpPost("upload")]
        //[Consumes("multipart/form-data")]
        //public async Task<IActionResult> Upload(IFormFile file)
        //{
        //    var totalTimer = Stopwatch.StartNew();
        //    var timings = new Dictionary<string, double>();
        //    var timer = Stopwatch.StartNew();

        //    if (file == null || file.Length == 0)
        //        return BadRequest("Please upload a PDF.");

        //    if (!Path.GetExtension(file.FileName)
        //        .Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        //        return BadRequest("Only PDF files are supported.");

        //    // 1. Calculate document hash
        //    string documentHash;

        //    using (var hashStream = file.OpenReadStream())
        //    {
        //        documentHash = await _documentHashService
        //            .CalculateHashAsync(hashStream);
        //    }

        //    timings["HashCalculation"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    // 2. Check whether exact document content already exists
        //    timer.Restart();

        //    var exists = await _qdrantService
        //        .DocumentExistsAsync(documentHash);

        //    timings["DuplicateCheck"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    if (exists)
        //    {
        //        totalTimer.Stop();

        //        timings["Total"] =
        //            totalTimer.Elapsed.TotalMilliseconds;

        //        _logger.LogInformation(
        //            "Duplicate document upload timings: {@Timings}",
        //            timings);

        //        return Ok(new
        //        {
        //            Message = "Document already exists.",
        //            DocumentHash = documentHash,
        //            StoredInQdrant = false,
        //            Timings = timings
        //        });
        //    }

        //    // 3. Find previous version using the same filename
        //    timer.Restart();

        //    var existingDocumentId = await _qdrantService
        //        .GetDocumentIdByFileNameAsync(file.FileName);

        //    timings["PreviousVersionLookup"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    // 4. Extract PDF text
        //    timer.Restart();

        //    using var pdfStream = file.OpenReadStream();

        //    var extractedText =
        //        _pdfTextExtractor.ExtractText(pdfStream);
        //    _logger.LogInformation(
        //        "Extracted PDF text: {ExtractedText}",
        //      extractedText);

        //    timings["PdfTextExtraction"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    if (string.IsNullOrWhiteSpace(extractedText))
        //        return BadRequest("No readable text found.");

        //    // 5. Split text into chunks
        //    timer.Restart();

        //    var chunks = _textChunker.ChunkText(extractedText);

        //    var texts = chunks.Select(x => x.Text).ToList();

        //    timings["TextChunking"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    // 6. Generate embeddings
        //    timer.Restart();

        //    var embeddings =
        //        await _embeddingService.GenerateEmbeddingsAsync(texts);

        //    timings["EmbeddingGeneration"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    // 7. Store new version in Qdrant
        //    timer.Restart();

        //    var documentId = Guid.NewGuid();

        //    await _qdrantService.StoreChunksAsync(
        //        documentId,
        //        documentHash,
        //        file.FileName,
        //        texts,
        //        embeddings);

        //    timings["QdrantStorage"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    // 8. Delete previous version after new version is stored
        //    if (existingDocumentId.HasValue)
        //    {
        //        timer.Restart();

        //        await _qdrantService.DeleteDocumentChunksAsync(
        //            existingDocumentId.Value);

        //        timings["PreviousVersionDeletion"] =
        //            timer.Elapsed.TotalMilliseconds;
        //    }

        //    totalTimer.Stop();

        //    timings["Total"] =
        //        totalTimer.Elapsed.TotalMilliseconds;

        //    _logger.LogInformation(
        //        "Document upload timings: {@Timings}",
        //        timings);

        //    return Ok(new
        //    {
        //        DocumentId = documentId,
        //        DocumentHash = documentHash,
        //        FileName = file.FileName,
        //        TotalChunks = chunks.Count,
        //        TotalEmbeddings = embeddings.Length,
        //        PreviousVersionReplaced = existingDocumentId.HasValue,
        //        StoredInQdrant = true,
        //        Timings = timings
        //    });
        //}

        [HttpPost("upload")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Upload(IFormFile file)
        {
            var totalTimer = Stopwatch.StartNew();
            var timings = new Dictionary<string, double>();
            var timer = Stopwatch.StartNew();

            if (file == null || file.Length == 0)
                return BadRequest("Please upload a document.");

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            if (extension is not ".pdf" and not ".jpg" and not ".jpeg" and not ".png")
                return BadRequest("Only PDF, JPG and PNG files are supported.");

            // 1. Calculate document hash
            string documentHash;

            using (var hashStream = file.OpenReadStream())
            {
                documentHash = await _documentHashService
                    .CalculateHashAsync(hashStream);
            }

            timings["HashCalculation"] =
                timer.Elapsed.TotalMilliseconds;

            // 2. Check whether exact document content already exists
            timer.Restart();

            var exists = await _qdrantService
                .DocumentExistsAsync(documentHash);

            timings["DuplicateCheck"] =
                timer.Elapsed.TotalMilliseconds;

            if (exists)
            {
                totalTimer.Stop();

                timings["Total"] =
                    totalTimer.Elapsed.TotalMilliseconds;

                _logger.LogInformation(
                    "Duplicate document upload timings: {@Timings}",
                    timings);

                return Ok(new
                {
                    Message = "Document already exists.",
                    DocumentHash = documentHash,
                    StoredInQdrant = false,
                    Timings = timings
                });
            }

            // 3. Find previous version using the same filename
            timer.Restart();

            var existingDocumentId = await _qdrantService
                .GetDocumentIdByFileNameAsync(file.FileName);

            timings["PreviousVersionLookup"] =
                timer.Elapsed.TotalMilliseconds;

            // 4. Extract text based on file type
            string extractedText;

            if (extension == ".pdf")
            {
                timer.Restart();

                // First try extracting selectable text using PdfPig.
                using (var pdfStream = file.OpenReadStream())
                {
                    extractedText =
                           await _pdfTextExtractor.ExtractTextAsync(pdfStream);
                }

                timings["PdfTextExtraction"] =
                    timer.Elapsed.TotalMilliseconds;

                // If PdfPig finds no text, use OCR for scanned PDFs.
                if (string.IsNullOrWhiteSpace(extractedText))
                {
                    timer.Restart();

                    using var ocrStream = file.OpenReadStream();

                    extractedText =
                        await _ocrService.ExtractTextFromPdfAsync(ocrStream);

                    timings["PdfOcrExtraction"] =
                        timer.Elapsed.TotalMilliseconds;
                }
            }
            else
            {
                // OCR directly for JPG and PNG images.
                timer.Restart();

                var tempPath = Path.Combine(
                    Path.GetTempPath(),
                    $"{Guid.NewGuid()}{extension}");

                try
                {
                    await using (var imageStream = System.IO.File.Create(tempPath))
                    {
                        await file.CopyToAsync(imageStream);
                    }

                    extractedText =
                        await _ocrService.ExtractTextFromImageAsync(tempPath);
                }
                finally
                {
                    if (System.IO.File.Exists(tempPath))
                        System.IO.File.Delete(tempPath);
                }

                timings["ImageOcrExtraction"] =
                    timer.Elapsed.TotalMilliseconds;
            }

            _logger.LogInformation(
                "Extracted document text: {ExtractedText}",
                extractedText);

            if (string.IsNullOrWhiteSpace(extractedText))
                return BadRequest("No readable text found in the uploaded document.");

            // 5. Split text into chunks
            timer.Restart();

            var chunks = _textChunker.ChunkText(extractedText);

            var texts = chunks.Select(x => x.Text).ToList();

            timings["TextChunking"] =
                timer.Elapsed.TotalMilliseconds;

            // 6. Generate embeddings
            timer.Restart();

            var embeddings =
                await _embeddingService.GenerateEmbeddingsAsync(texts);

            timings["EmbeddingGeneration"] =
                timer.Elapsed.TotalMilliseconds;

            // 7. Store new version in Qdrant
            timer.Restart();

            var documentId = Guid.NewGuid();

            await _qdrantService.StoreChunksAsync(
                documentId,
                documentHash,
                file.FileName,
                texts,
                embeddings);

            timings["QdrantStorage"] =
                timer.Elapsed.TotalMilliseconds;

            // 8. Delete previous version after new version is stored
            if (existingDocumentId.HasValue)
            {
                timer.Restart();

                await _qdrantService.DeleteDocumentChunksAsync(
                    existingDocumentId.Value);

                timings["PreviousVersionDeletion"] =
                    timer.Elapsed.TotalMilliseconds;
            }

            totalTimer.Stop();

            timings["Total"] =
                totalTimer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Document upload timings: {@Timings}",
                timings);

            return Ok(new
            {
                DocumentId = documentId,
                DocumentHash = documentHash,
                FileName = file.FileName,
                TotalChunks = chunks.Count,
                TotalEmbeddings = embeddings.Length,
                PreviousVersionReplaced = existingDocumentId.HasValue,
                StoredInQdrant = true,
                Timings = timings
            });
        }

        [HttpPost("search")]
        public async Task<IActionResult> Search(
            [FromBody] SearchRequest request)
        {
            var totalTimer = Stopwatch.StartNew();
            var timings = new Dictionary<string, double>();
            var timer = Stopwatch.StartNew();

            if (string.IsNullOrWhiteSpace(request.Question))
                return BadRequest("Please provide a question.");

            // 1. Rewrite the original question
            var rewrittenQuery =
                await _queryRewritingService.RewriteQueryAsync(
                    request.Question);

            timings["QueryRewriting"] =
                timer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Original question: {OriginalQuestion}",
                request.Question);

            _logger.LogInformation(
                "Rewritten query: {RewrittenQuery}",
                rewrittenQuery);

            // 2. Generate embedding from rewritten query
            timer.Restart();

            var embeddings =
                await _embeddingService.GenerateEmbeddingsAsync(
                    new List<string> { rewrittenQuery });

            timings["QuestionEmbedding"] =
                timer.Elapsed.TotalMilliseconds;

            if (embeddings.Length == 0 || embeddings[0].Length == 0)
                return StatusCode(500, "Query embedding generation failed.");

            var queryEmbedding = embeddings[0];

            // 3. Vector search
            timer.Restart();

            var relevantChunks =
                await _qdrantService.SearchSimilarChunksAsync(
                    queryEmbedding,
                    topK: 3,
                    documentId: request.DocumentId);

            timings["QdrantSearch"] =
                timer.Elapsed.TotalMilliseconds;

            // 4. Keyword search
            timer.Restart();

            var keywordChunks =
                await _qdrantService.SearchKeywordChunksAsync(
                    request.Question,
                    topK: 3,
                    documentId: request.DocumentId);

            timings["KeywordSearch"] =
                timer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Vector search returned {VectorCount} chunks. Keyword search returned {KeywordCount} chunks.",
                relevantChunks.Count,
                keywordChunks.Count);

            _logger.LogInformation(
                "Vector chunks: {@Chunks}",
                relevantChunks.Select(x => new
                {
                    x.FileName,
                    x.ChunkIndex,
                    x.Score
                }));

            _logger.LogInformation(
                "Keyword chunks: {@Chunks}",
                keywordChunks.Select(x => new
                {
                    x.FileName,
                    x.ChunkIndex
                }));

            // 5. Apply similarity threshold to vector results
            timer.Restart();

            const float minimumScore = 0.50f;

            relevantChunks = relevantChunks
                .Where(chunk => chunk.Score >= minimumScore)
                .ToList();

            timings["SimilarityFiltering"] =
                timer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Chunks after threshold filtering: {Count}",
                relevantChunks.Count);

            // 6. Return fallback if no relevant chunks are found
            if (relevantChunks.Count == 0)
            {
                totalTimer.Stop();

                timings["Total"] =
                    totalTimer.Elapsed.TotalMilliseconds;

                _logger.LogInformation(
                    "Search timings (no relevant chunks): {@Timings}",
                    timings);

                return Ok(new
                {
                    Question = request.Question,
                    Answer = "I could not find relevant information in the uploaded documents.",
                    Sources = new List<object>(),
                    Timings = timings
                });
            }

            // 7. Generate answer using retrieved context
            timer.Restart();

            var answer =
                await _chatCompletionService.GenerateAnswerAsync(
                    request.Question,
                    relevantChunks);

            timings["LlmGeneration"] =
                timer.Elapsed.TotalMilliseconds;

            // 8. Return answer and source information
            totalTimer.Stop();

            timings["Total"] =
                totalTimer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Search timings: {@Timings}",
                timings);

            return Ok(new
            {
                Question = request.Question,
                Answer = answer,
                Sources = relevantChunks.Select(chunk => new
                {
                    chunk.FileName,
                    chunk.ChunkIndex,
                    chunk.Score
                }),
                Timings = timings
            });
        }

        [HttpPost("ocr-pdf-test")]
        public async Task<IActionResult> TestPdfOcr(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("Please upload a PDF.");

            if (!Path.GetExtension(file.FileName)
                .Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                return BadRequest("Only PDF files are supported.");

            await using var stream = file.OpenReadStream();

            var extractedText =
                await _ocrService.ExtractTextFromPdfAsync(stream);

            return Ok(new
            {
                fileName = file.FileName,
                extractedText
            });
        }
    }

}