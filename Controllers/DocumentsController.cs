
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using DocumentRAG.Models;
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
        private readonly IDocumentHashService _documentHashService;
        private readonly IChatCompletionService _chatCompletionService;
        private readonly ILogger<DocumentsController> _logger;
        private readonly IOcrService _ocrService;
        private readonly RetrievalPipeline _retrievalPipeline;
        private readonly SearchResponseCache _responseCache;

        public DocumentsController(
            IPdfTextExtractor pdfTextExtractor,
            ITextChunker textChunker,
            IEmbeddingService embeddingService,
            IQdrantService qdrantService,
            IDocumentHashService documentHashService,
            IChatCompletionService chatCompletionService,
            ILogger<DocumentsController> logger,
            IOcrService ocrService,
            RetrievalPipeline retrievalPipeline,
            SearchResponseCache responseCache)
        {
            _responseCache = responseCache;
            _pdfTextExtractor = pdfTextExtractor;
            _textChunker = textChunker;
            _embeddingService = embeddingService;
            _qdrantService = qdrantService;
            _documentHashService = documentHashService;
            _chatCompletionService = chatCompletionService;
            _logger = logger;
            _ocrService = ocrService;
            _retrievalPipeline = retrievalPipeline;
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

            // Never log full document text at Information level (size and data privacy).
            _logger.LogInformation(
                "Extracted {Characters} characters of document text.",
                extractedText?.Length ?? 0);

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

            // Cached answers may be based on the old document set.
            _responseCache.Invalidate();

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

        // ---------------- Admin: see and remove the company's documents ----------------
        // Demo only: there is no login, so anyone can call these. A real app allows them to admins only.

        /// <summary>Every uploaded document and how many chunks it has.</summary>
        [HttpGet]
        public async Task<IActionResult> List(CancellationToken ct)
        {
            return Ok(await _qdrantService.ListDocumentsAsync(ct));
        }

        /// <summary>Removes one document: the agents can no longer find it.</summary>
        [HttpDelete("{documentId:guid}")]
        public async Task<IActionResult> Delete(Guid documentId)
        {
            await _qdrantService.DeleteDocumentChunksAsync(documentId);

            // Cached answers may quote the removed document.
            _responseCache.Invalidate();

            _logger.LogWarning("Document {DocumentId} was deleted.", documentId);
            return NoContent();
        }

        /// <summary>
        /// Start fresh: removes EVERY document. The caller must send ?confirm=DELETE-ALL,
        /// so it can never happen by an accidental click or a mistyped request.
        /// </summary>
        [HttpDelete]
        public async Task<IActionResult> DeleteAll([FromQuery] string? confirm, CancellationToken ct)
        {
            if (confirm != "DELETE-ALL")
            {
                return BadRequest("To delete every document, send ?confirm=DELETE-ALL.");
            }

            var deletedChunks = await _qdrantService.DeleteAllChunksAsync(ct);
            _responseCache.Invalidate();

            return Ok(new { DeletedChunks = deletedChunks });
        }


        [HttpPost("search")]
        public async Task<IActionResult> Search(
            [FromBody] SearchRequest request,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.Question))
                return BadRequest("Please provide a question.");

            var requestTimer = Stopwatch.StartNew();

            if (_responseCache.TryGet(request, out var cached) && cached is JsonObject stored)
            {
                // The stored copy still carries the FIRST run's timings (e.g. Total 2000 ms).
                // Mark the hit and report how long it really took, so a cached answer
                // doesn't look slow.
                var hit = (JsonObject)stored.DeepClone();
                hit["cached"] = true;
                hit["servedInMs"] = Math.Round(requestTimer.Elapsed.TotalMilliseconds, 2);

                _logger.LogInformation("Search cache HIT in {Ms:F1} ms: {Question}", requestTimer.Elapsed.TotalMilliseconds, request.Question);

                Response.Headers["X-Cache"] = "HIT";
                return Ok(hit);
            }

            IActionResult result;

            try
            {
                result = await SearchCoreAsync(request, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The client disconnected or gave up waiting (usually a slow LLM call).
                // Nobody is listening for a response, so stop quietly instead of
                // surfacing an unhandled exception. 499 = "client closed request".
                _logger.LogWarning("Search cancelled by the client after it stopped waiting: {Question}", request.Question);
                return StatusCode(499);
            }

            Response.Headers["X-Cache"] = "MISS";

            if (result is not OkObjectResult { Value: not null } ok)
                return result;

            // Stored as JSON (same camelCase shape the API returns) so a hit can be annotated.
            var response = JsonSerializer.SerializeToNode(ok.Value, JsonSerializerOptions.Web)!.AsObject();
            response["cached"] = false;
            response["servedInMs"] = Math.Round(requestTimer.Elapsed.TotalMilliseconds, 2);

            _responseCache.Set(request, response);
            return Ok(response);
        }

        private async Task<IActionResult> SearchCoreAsync(
            SearchRequest request,
            CancellationToken cancellationToken)
        {
            var totalTimer = Stopwatch.StartNew();

            var settings = new RetrievalSettings
            {
                DocumentId = request.DocumentId,
                RerankingMode = request.RerankingMode,
                FinalTopK = request.TopK
            };

            // 1-3. Rewrite + hybrid retrieval (vector + BM25) + weighted RRF
            CandidateSet candidates;

            try
            {
                if (request.RerankingMode != null)
                    RerankingModes.Normalize(request.RerankingMode);

                candidates = await _retrievalPipeline.RetrieveCandidatesAsync(
                    request.Question, settings, cancellationToken);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ex.Message);
            }

            // 4. Weak semantic match: decide between general knowledge and the documents.
            //    A company-specific question still tries the retrieved candidates; the
            //    answer prompt replies "not found" when they do not support an answer.
            if (!candidates.IsAnswerable || candidates.Candidates.Count == 0)
            {
                var classificationTimer = Stopwatch.StartNew();

                var isCompanySpecific = await IsCompanySpecificQuestionAsync(
                    request.Question,
                    candidates.Candidates
                        .Take(3)
                        .Select(c => $"{c.FileName}: \"{string.Join(' ', c.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(40))}...\"")
                        .ToList(),
                    cancellationToken);

                candidates.Timings["QuestionClassification"] = classificationTimer.Elapsed.TotalMilliseconds;

                if (!isCompanySpecific || candidates.Candidates.Count == 0)
                {
                    return await AnswerWithoutDocumentsAsync(request, candidates, isCompanySpecific, totalTimer, cancellationToken);
                }

                _logger.LogInformation(
                    "Company-specific question with a weak match (top vector {Top:F3}); answering from the retrieved candidates.",
                    candidates.TopVectorScore);
            }

            // 5. Rerank (Baseline | LLM | CrossEncoder, with graceful fallback)
            var rerank = await _retrievalPipeline.RerankAsync(candidates, settings, cancellationToken);

            // 6. Small-to-big: expand children to parent context within the word budget
            var context = _retrievalPipeline.BuildContext(rerank.Chunks, settings, candidates.Timings);

            // 7. Grounded, cited answer
            var generationTimer = Stopwatch.StartNew();

            var answer = await _chatCompletionService.GenerateAnswerAsync(
                request.Question, context, cancellationToken);

            candidates.Timings["LlmGeneration"] = generationTimer.Elapsed.TotalMilliseconds;
            candidates.Timings["Total"] = totalTimer.Elapsed.TotalMilliseconds;

            _logger.LogInformation(
                "Search answered in {Total:F0} ms with {Mode} reranking ({Context} context chunks). Timings: {@Timings}",
                totalTimer.Elapsed.TotalMilliseconds,
                rerank.AppliedMode,
                context.Count,
                candidates.Timings);

            return Ok(new
            {
                Question = request.Question,
                Answer = answer,
                AnswerMode = AnswerHeuristics.IsAbstention(answer) ? "DocumentNotFound" : "UploadedDocuments",
                Provider = $"{_chatCompletionService.ProviderName} ({_chatCompletionService.ModelName})",
                RerankingMode = rerank.AppliedMode,
                RerankFellBack = rerank.FellBack,
                Sources = context.Select((chunk, i) => new
                {
                    Citation = i + 1,
                    chunk.FileName,
                    chunk.ChunkIndex,
                    chunk.ParentChunkIndex,
                    chunk.Score,
                    chunk.RerankScore
                }),
                Diagnostics = request.IncludeDiagnostics
                    ? new
                    {
                        candidates.SearchQuery,
                        candidates.RewriteSkipped,
                        candidates.VectorHitCount,
                        candidates.KeywordHitCount,
                        candidates.TopVectorScore,
                        Candidates = candidates.Candidates.Select(c => new
                        {
                            c.FileName, c.ChunkIndex, FusedScore = c.Score,
                            c.VectorScore, c.VectorRank, c.KeywordScore, c.KeywordRank
                        }),
                        Reranked = rerank.Chunks.Select(c => new { c.FileName, c.ChunkIndex, c.RerankScore }),
                        rerank.Error
                    }
                    : null,
                Timings = candidates.Timings.ToDictionary(t => t.Key, t => Math.Round(t.Value, 1))
            });
        }

        private async Task<IActionResult> AnswerWithoutDocumentsAsync(
            SearchRequest request,
            CandidateSet candidates,
            bool isCompanySpecific,
            Stopwatch totalTimer,
            CancellationToken cancellationToken)
        {
            _logger.LogInformation(
                "Answering without documents (top vector score {Top:F3} < {Threshold}, company-specific {Company}).",
                candidates.TopVectorScore,
                _retrievalPipeline.Options.AnswerableVectorScore,
                isCompanySpecific);

            if (isCompanySpecific)
            {
                candidates.Timings["Total"] = totalTimer.Elapsed.TotalMilliseconds;

                return Ok(new
                {
                    Question = request.Question,
                    Answer = PromptTemplates.NotFoundAnswer,
                    AnswerMode = "DocumentNotFound",
                    Sources = Array.Empty<object>(),
                    Timings = candidates.Timings
                });
            }

            var generalPrompt = $"""
                You are a helpful general-purpose AI assistant.

                Answer the following question using your general knowledge.

                Rules:
                1. Do not claim that the answer comes from uploaded documents.
                2. Give a clear and useful answer.
                3. If you are uncertain, clearly say so.

                Question: {request.Question}
                """;

            var generationTimer = Stopwatch.StartNew();

            var generalAnswer = await _chatCompletionService.GenerateCompletionAsync(
                generalPrompt,
                CompletionOptions.Text(maxTokens: 800),
                cancellationToken);

            candidates.Timings["GeneralAnswerGeneration"] = generationTimer.Elapsed.TotalMilliseconds;
            candidates.Timings["Total"] = totalTimer.Elapsed.TotalMilliseconds;

            return Ok(new
            {
                Question = request.Question,
                Answer = generalAnswer,
                AnswerMode = "GeneralKnowledge",
                Sources = Array.Empty<object>(),
                Timings = candidates.Timings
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


        private async Task<bool> IsCompanySpecificQuestionAsync(
            string question,
            IReadOnlyList<string> candidateExcerpts,
            CancellationToken cancellationToken)
        {
            var normalizedQuestion = question.ToLowerInvariant();

            // Showing the classifier the closest document excerpts lets a small model
            // recognise short or abbreviated questions ("what about wfh?").
            var documentHint = candidateExcerpts.Count == 0
                ? string.Empty
                : $"""

                Closest excerpts from the uploaded company documents:
                {string.Join("\n", candidateExcerpts.Select(d => $"- {d}"))}
                If the question is about a topic these excerpts cover, it is COMPANY_SPECIFIC.
                """;

            // Clearly general topics that do not require company documents.
            var generalKeywords = new[]
            {
                "trip", "travel", "vacation", "tourism", "itinerary",
                "holiday destination", "sightseeing", "tourist places",
                "weather", "programming", "technology", "education"
            };

            // Clearly workplace questions (checked first: "company travel policy" is not general): skip the LLM call (faster and more reliable
            // than a small model, which sometimes calls "company dress code" GENERAL).
            var companyTerms = new HashSet<string>
            {
                "company", "employee", "employees", "employer", "policy", "policies",
                "hr", "manager", "leave", "attendance", "payroll", "salary", "wfh",
                "office", "colleague", "colleagues", "our"
            };

            if (TextTokenizer.Tokenize(question).Any(companyTerms.Contains))
            {
                _logger.LogInformation("Company-specific question identified using keyword rules.");
                return true;
            }

            if (generalKeywords.Any(normalizedQuestion.Contains))
            {
                _logger.LogInformation("General question identified using keyword rules.");
                return false;
            }

            var prompt = $$"""
                Classify the question into exactly one category.

                GENERAL: public knowledge, general advice, travel, technology,
                education, personal planning, hobbies and everyday topics.

                COMPANY_SPECIFIC: a particular company's internal policies, employee
                rules, leave, attendance, remote work / work from home, procedures, or
                anything that depends on uploaded company documents. Workplace
                abbreviations such as WFH, PTO or HR refer to company policies.
                {{documentHint}}

                Examples:
                "How should I plan my Goa trip?" -> GENERAL
                "How many days of annual leave can employees take?" -> COMPANY_SPECIFIC
                "What is the employee attendance policy?" -> COMPANY_SPECIFIC

                Question: {{question}}

                Return ONLY this JSON: {"category": "GENERAL"} or {"category": "COMPANY_SPECIFIC"}
                """;

            try
            {
                var result = await _chatCompletionService.GenerateCompletionAsync(
                    prompt,
                    CompletionOptions.Json(maxTokens: 30),
                    cancellationToken);

                // Parse the category explicitly. The previous check compared the raw
                // (JSON-forced) output to "GENERAL", so it almost always returned true.
                var upper = result.ToUpperInvariant();

                if (upper.Contains("COMPANY_SPECIFIC"))
                    return true;

                if (upper.Contains("GENERAL"))
                    return false;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Question classification failed.");
            }

            // Unknown: be safe and do not invent company information.
            return true;
        }
    }
}
