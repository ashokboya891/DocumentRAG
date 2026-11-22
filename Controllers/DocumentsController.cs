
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
        private readonly IHybridSearchService _hybridSearchService;

        public DocumentsController(
            IPdfTextExtractor pdfTextExtractor,
            ITextChunker textChunker,
            IEmbeddingService embeddingService,
            IQdrantService qdrantService,
            IDocumentHashService documentHashService,
            IChatCompletionService chatCompletionService,
            ILogger<DocumentsController> logger,
            IOcrService ocrService,
            IQueryRewritingService queryRewritingService,
            IHybridSearchService hybridSearchService)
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
            _hybridSearchService = hybridSearchService;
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
      chunks,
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

            var vectorChunks =
                await _qdrantService.SearchSimilarChunksAsync(
                    queryEmbedding,
                    topK: 3,
                    documentId: request.DocumentId);

            timings["QdrantSearch"] =
                timer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Vector search returned {VectorCount} chunks.",
                vectorChunks.Count);

            // 4. Apply similarity threshold to vector results
            timer.Restart();

            const float minimumScore = 0.50f;

            vectorChunks = vectorChunks
                .Where(chunk => chunk.Score >= minimumScore)
                .ToList();

            timings["SimilarityFiltering"] =
                timer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Vector chunks after threshold filtering: {@Chunks}",
                vectorChunks.Select(x => new
                {
                    x.FileName,
                    x.ChunkIndex,
                    x.Score
                }));

            // 5. Keyword search
            timer.Restart();

            var keywordChunks =
                await _qdrantService.SearchKeywordChunksAsync(
                    request.Question,
                    topK: 3,
                    documentId: request.DocumentId);

            timings["KeywordSearch"] =
                timer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Keyword search returned {KeywordCount} chunks.",
                keywordChunks.Count);

            _logger.LogInformation(
                "Keyword chunks: {@Chunks}",
                keywordChunks.Select(x => new
                {
                    x.FileName,
                    x.ChunkIndex
                }));

            // 6. Combine vector and keyword results using RRF
            timer.Restart();

            var relevantChunks =
                _hybridSearchService.CombineResults(
                    vectorChunks,
                    keywordChunks,
                    topK: 3);

            timings["HybridSearch"] =
                timer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Hybrid search returned {HybridCount} chunks.",
                relevantChunks.Count);

            _logger.LogInformation(
                "Hybrid search results: {@Chunks}",
                relevantChunks.Select(x => new
                {
                    x.FileName,
                    x.ChunkIndex,
                    x.Score
                }));
            // Reject keyword-only results when vector search finds no
            // sufficiently similar document chunks.
            if (vectorChunks.Count == 0)
            {
                relevantChunks.Clear();

                _logger.LogWarning(
                    "No relevant vector chunks found. Rejecting keyword-only results.");
            }

            // 7. No retrieved chunks: select the knowledge source
            if (relevantChunks.Count == 0)
            {
                timer.Restart();

                var isCompanySpecific =
                    await IsCompanySpecificQuestionAsync(
                        request.Question);

                timings["QuestionClassification"] =
                    timer.Elapsed.TotalMilliseconds;

                _logger.LogInformation(
                    "Question classification: {Classification}",
                    isCompanySpecific ? "COMPANY_SPECIFIC" : "GENERAL");

                // Company-specific question: do not invent company information.
                if (isCompanySpecific)
                {
                    totalTimer.Stop();

                    timings["Total"] =
                        totalTimer.Elapsed.TotalMilliseconds;

                    return Ok(new
                    {
                        Question = request.Question,
                        Answer = "I could not find this information in the uploaded documents.",
                        AnswerMode = "DocumentNotFound",
                        Sources = new List<object>(),
                        Timings = timings
                    });
                }

                // General question: use the LLM's general knowledge.
                timer.Restart();

                var generalPrompt = $"""
        You are a helpful general-purpose AI assistant.

        Answer the following question using your general knowledge.

        Rules:
        1. Do not claim that the answer comes from uploaded documents.
        2. Give a clear and useful answer.
        3. If you are uncertain, clearly say so.

        Question: {request.Question}

        Answer:
        """;

                var generalAnswer =
                    await _chatCompletionService.GenerateCompletionAsync(
                        generalPrompt);

                timings["GeneralAnswerGeneration"] =
                    timer.Elapsed.TotalMilliseconds;

                totalTimer.Stop();

                timings["Total"] =
                    totalTimer.Elapsed.TotalMilliseconds;

                return Ok(new
                {
                    Question = request.Question,
                    Answer = generalAnswer,
                    AnswerMode = "GeneralKnowledge",
                    Sources = new List<object>(),
                    Timings = timings
                });
            }

            // 8. Select unique parent chunks
            timer.Restart();

            var parentChunks = relevantChunks
                .GroupBy(chunk => chunk.ParentId)
                .Select(group =>
                {
                    var chunk = group.First();

                    return new RetrievedChunk
                    {
                        DocumentId = chunk.DocumentId,
                        DocumentHash = chunk.DocumentHash,
                        FileName = chunk.FileName,
                        ChunkIndex = chunk.ParentChunkIndex,
                        ParentId = chunk.ParentId,
                        ParentChunkIndex = chunk.ParentChunkIndex,
                        ParentText = chunk.ParentText,
                        Text = chunk.ParentText,
                        Score = group.Max(x => x.Score)
                    };
                })
                .ToList();

            timings["ParentContextSelection"] =
                timer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Hybrid retrieved {ChildCount} child chunks and selected {ParentCount} unique parent chunks.",
                relevantChunks.Count,
                parentChunks.Count);

            // 9. Generate answer using parent context
            timer.Restart();

            var answer =
                await _chatCompletionService.GenerateAnswerAsync(
                    request.Question,
                    parentChunks);

            timings["LlmGeneration"] =
                timer.Elapsed.TotalMilliseconds;

            totalTimer.Stop();

            timings["Total"] =
                totalTimer.Elapsed.TotalMilliseconds;

            return Ok(new
            {
                Question = request.Question,
                Answer = answer,
                AnswerMode = "UploadedDocuments",
                Sources = parentChunks.Select(chunk => new
                {
                    chunk.FileName,
                    chunk.ChunkIndex,
                    chunk.Score
                }),
                Timings = timings
            });
        }

        //[HttpPost("search")]
        //public async Task<IActionResult> Search(
        //    [FromBody] SearchRequest request)
        //{
        //    var totalTimer = Stopwatch.StartNew();
        //    var timings = new Dictionary<string, double>();
        //    var timer = Stopwatch.StartNew();

        //    if (string.IsNullOrWhiteSpace(request.Question))
        //        return BadRequest("Please provide a question.");

        //    // 1. Rewrite the original question
        //    var rewrittenQuery =
        //        await _queryRewritingService.RewriteQueryAsync(
        //            request.Question);

        //    timings["QueryRewriting"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    _logger.LogInformation(
        //        "Original question: {OriginalQuestion}",
        //        request.Question);

        //    _logger.LogInformation(
        //        "Rewritten query: {RewrittenQuery}",
        //        rewrittenQuery);

        //    // 2. Generate embedding from rewritten query
        //    timer.Restart();

        //    var embeddings =
        //        await _embeddingService.GenerateEmbeddingsAsync(
        //            new List<string> { rewrittenQuery });

        //    timings["QuestionEmbedding"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    if (embeddings.Length == 0 || embeddings[0].Length == 0)
        //        return StatusCode(500, "Query embedding generation failed.");

        //    var queryEmbedding = embeddings[0];

        //    // 3. Vector search
        //    timer.Restart();

        //    var vectorChunks =
        //        await _qdrantService.SearchSimilarChunksAsync(
        //            queryEmbedding,
        //            topK: 3,
        //            documentId: request.DocumentId);

        //    timings["QdrantSearch"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    _logger.LogInformation(
        //        "Vector search returned {VectorCount} chunks.",
        //        vectorChunks.Count);

        //    // 4. Apply similarity threshold to vector results
        //    timer.Restart();

        //    const float minimumScore = 0.50f;

        //    vectorChunks = vectorChunks
        //        .Where(chunk => chunk.Score >= minimumScore)
        //        .ToList();

        //    timings["SimilarityFiltering"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    _logger.LogInformation(
        //        "Vector chunks after threshold filtering: {@Chunks}",
        //        vectorChunks.Select(x => new
        //        {
        //            x.FileName,
        //            x.ChunkIndex,
        //            x.Score
        //        }));

        //    // 5. Keyword search
        //    timer.Restart();

        //    var keywordChunks =
        //        await _qdrantService.SearchKeywordChunksAsync(
        //            request.Question,
        //            topK: 3,
        //            documentId: request.DocumentId);

        //    timings["KeywordSearch"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    _logger.LogInformation(
        //        "Keyword search returned {KeywordCount} chunks.",
        //        keywordChunks.Count);

        //    _logger.LogInformation(
        //        "Keyword chunks: {@Chunks}",
        //        keywordChunks.Select(x => new
        //        {
        //            x.FileName,
        //            x.ChunkIndex
        //        }));

        //    // 6. Combine vector and keyword results using RRF
        //    timer.Restart();

        //    var relevantChunks =
        //        _hybridSearchService.CombineResults(
        //            vectorChunks,
        //            keywordChunks,
        //            topK: 3);

        //    timings["HybridSearch"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    _logger.LogInformation(
        //        "Hybrid search returned {HybridCount} chunks.",
        //        relevantChunks.Count);

        //    _logger.LogInformation(
        //        "Hybrid search results: {@Chunks}",
        //        relevantChunks.Select(x => new
        //        {
        //            x.FileName,
        //            x.ChunkIndex,
        //            x.Score
        //        }));

        //    // 7. Return fallback if no relevant chunks are found
        //    if (relevantChunks.Count == 0)
        //    {
        //        totalTimer.Stop();

        //        timings["Total"] =
        //            totalTimer.Elapsed.TotalMilliseconds;

        //        _logger.LogInformation(
        //            "Search timings (no relevant chunks): {@Timings}",
        //            timings);

        //        return Ok(new
        //        {
        //            Question = request.Question,
        //            Answer = "I could not find relevant information in the uploaded documents.",
        //            Sources = new List<object>(),
        //            Timings = timings
        //        });
        //    }

        //    // 8. Select unique parent chunks
        //    timer.Restart();

        //    var parentChunks = relevantChunks
        //        .GroupBy(chunk => chunk.ParentId)
        //        .Select(group =>
        //        {
        //            var chunk = group.First();

        //            return new RetrievedChunk
        //            {
        //                DocumentId = chunk.DocumentId,
        //                DocumentHash = chunk.DocumentHash,
        //                FileName = chunk.FileName,
        //                ChunkIndex = chunk.ParentChunkIndex,
        //                ParentId = chunk.ParentId,
        //                ParentChunkIndex = chunk.ParentChunkIndex,
        //                ParentText = chunk.ParentText,
        //                Text = chunk.ParentText,
        //                Score = group.Max(x => x.Score)
        //            };
        //        })
        //        .ToList();

        //    timings["ParentContextSelection"] =
        //        timer.Elapsed.TotalMilliseconds;

        //    _logger.LogInformation(
        //        "Hybrid retrieved {ChildCount} child chunks and selected {ParentCount} unique parent chunks.",
        //        relevantChunks.Count,
        //        parentChunks.Count);

        //    // 9. Generate answer using parent context
        //    timer.Restart();

        //    var answer =
        //        await _chatCompletionService.GenerateAnswerAsync(
        //            request.Question,
        //            parentChunks);

        //    timings["LlmGeneration"] =
        //        timer.Elapsed.TotalMilliseconds;


        //    return Ok(new
        //    {
        //        Question = request.Question,
        //        Answer = answer,
        //        Sources = parentChunks.Select(chunk => new
        //        {
        //            chunk.FileName,
        //            chunk.ChunkIndex,
        //            chunk.Score
        //        }),
        //        Timings = timings
        //    });
        //}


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


        private async Task<bool> IsCompanySpecificQuestionAsync(string question)
        {
            var normalizedQuestion = question.ToLowerInvariant();

            // Clearly general topics that do not require company documents.
            var generalKeywords = new[]
            {
        "trip",
        "travel",
        "vacation",
        "tourism",
        "itinerary",
        "holiday destination",
        "sightseeing",
        "tourist places",
        "weather",
        "programming",
        "technology",
        "education"
    };

            if (generalKeywords.Any(keyword =>
                normalizedQuestion.Contains(keyword)))
            {
                _logger.LogInformation(
                    "General question identified using keyword rules.");

                return false;
            }

            // Use LLM for questions that need further classification.
            var prompt = $"""
    Classify the following question into exactly one category.

    GENERAL:
    Public knowledge, general advice, travel, technology,
    education, personal planning, hobbies, and everyday topics.

    COMPANY_SPECIFIC:
    Questions about a particular company's internal policies,
    employee rules, leave, attendance, procedures, or information
    that depends on uploaded company documents.

    Examples:
    Question: How should I plan my Goa trip?
    Classification: GENERAL

    Question: How many days of annual leave can employees take?
    Classification: COMPANY_SPECIFIC

    Question: What is the employee attendance policy?
    Classification: COMPANY_SPECIFIC

    Return ONLY:
    GENERAL
    or
    COMPANY_SPECIFIC

    Question: {question}
    """;

            var result =
                await _chatCompletionService.GenerateCompletionAsync(prompt);

            var classification = result.Trim().ToUpperInvariant();

            return classification != "GENERAL";
        }

    }

}