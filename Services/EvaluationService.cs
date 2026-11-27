
using DocumentRAG.Models;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Services.Interfaces;
using System.Diagnostics;
using System.Text.Json;

namespace DocumentRAG.Services;

public class EvaluationService : IEvaluationService
{
    private readonly IEmbeddingService _embeddingService;
    private readonly IQdrantService _qdrantService;
    private readonly IRetrievalEvaluationService _retrievalEvaluationService;
    private readonly IWebHostEnvironment _environment;
    private readonly IChatCompletionService _chatCompletionService;
    private readonly IFaithfulnessEvaluationService _faithfulnessEvaluationService;
    private readonly IAnswerRelevanceEvaluationService _answerRelevanceEvaluationService;
    private readonly EvaluationFailureAnalyzer _failureAnalyzer;
    private readonly IRerankingService _rerankingService;
    private readonly ICrossEncoderService _crossEncoderService;

    public EvaluationService(
        IEmbeddingService embeddingService,
        IQdrantService qdrantService,
        IRetrievalEvaluationService retrievalEvaluationService,
        IWebHostEnvironment environment,
        IChatCompletionService chatCompletionService,
        IFaithfulnessEvaluationService faithfulnessEvaluationService,
        IAnswerRelevanceEvaluationService answerRelevanceEvaluationService,
        EvaluationFailureAnalyzer failureAnalyzer,
        IRerankingService rerankingService,
        ICrossEncoderService crossEncoderService)
    {
        _embeddingService = embeddingService;
        _qdrantService = qdrantService;
        _retrievalEvaluationService = retrievalEvaluationService;
        _environment = environment;
        _chatCompletionService = chatCompletionService;
        _faithfulnessEvaluationService = faithfulnessEvaluationService;
        _answerRelevanceEvaluationService = answerRelevanceEvaluationService;
        _failureAnalyzer = failureAnalyzer;
        _rerankingService = rerankingService;
        _crossEncoderService = crossEncoderService;
    }

    public async Task<AggregateEvaluationReport> EvaluateAsync(
        EvaluationRequest request)
    {
        if (request.TopK <= 0)
        {
            throw new ArgumentException(
                "TopK must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(request.RerankingMode))
        {
            throw new ArgumentException(
                "RerankingMode cannot be empty.");
        }

        var datasetPath = Path.Combine(
            _environment.ContentRootPath,
            "Evaluation",
            "rag-test-dataset.json");

        var json = await File.ReadAllTextAsync(datasetPath);

        var testCases =
            JsonSerializer.Deserialize<List<EvaluationTestCase>>(
                json,
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                }) ?? [];

        if (request.TestCaseIds is not null)
        {
            testCases = testCases
                .Where(x => request.TestCaseIds.Contains(x.Id))
                .ToList();
        }

        var results = new List<EvaluationResult>();

        foreach (var testCase in testCases)
        {
            var stopwatch = Stopwatch.StartNew();

            // Step 1: Generate question embedding
            // Step 1: Generate question embedding
            var embeddings =
                await _embeddingService.GenerateEmbeddingsAsync(
                    [testCase.Question]);

            if (embeddings.Length == 0 || embeddings[0].Length == 0)
            {
                throw new InvalidOperationException(
                    $"Embedding generation failed for test case {testCase.Id}.");
            }

            // Step 2: Retrieve candidate child chunks from Qdrant
            var candidateK = Math.Max(request.TopK * 3, request.TopK);

            var retrievedChunks =
                    await _qdrantService.SearchSimilarChunksAsync(
                         embeddings[0],
                        candidateK,
                        minimumSimilarityScore: 0.30f);

            Console.WriteLine(
                $"TestCase: {testCase.Id} | Qdrant candidates: {retrievedChunks.Count}");

            // Step 3: Select retrieval strategy
            List<RetrievedChunk> selectedChunks;

            switch (request.RerankingMode.Trim().ToUpperInvariant())
            {
                case "BASELINE":

                    // Keep the original Qdrant retrieval order.
                    // No reranking is performed.
                    selectedChunks = retrievedChunks
                        .Take(request.TopK)
                        .ToList();

                    break;

                case "LLM":

                    // Existing Gemma-based LLM reranking.
                    selectedChunks =
                        await _rerankingService.RerankAsync(
                            testCase.Question,
                            retrievedChunks,
                            request.TopK);

                    break;

                case "CROSSENCODER":

                    // Hugging Face Cross-Encoder through Python FastAPI.
                    selectedChunks =
                        await _crossEncoderService.RerankAsync(
                            testCase.Question,
                            retrievedChunks,
                            request.TopK);

                    break;

                default:

                    throw new ArgumentException(
                        "Invalid RerankingMode. Supported values: Baseline, LLM, CrossEncoder.");
            }

            Console.WriteLine(
                $"TestCase: {testCase.Id} | Mode: {request.RerankingMode} | Selected chunks: {selectedChunks.Count}");

            // ==========================================
            // CHILD-ONLY EVALUATION
            // ==========================================

            // Step 4: Generate answer using selected child chunks
            var generatedAnswer =
                await _chatCompletionService.GenerateAnswerAsync(
                    testCase.Question,
                    selectedChunks);

            // Step 5: Prepare child context
            var contextText = string.Join(
                "\n\n",
                selectedChunks.Select(x => x.Text));

            // Step 6: Evaluate child-only faithfulness
            var faithfulnessResult =
                await _faithfulnessEvaluationService.EvaluateAsync(
                    testCase.Question,
                    contextText,
                    generatedAnswer);

            // Step 7: Evaluate child-only answer relevance
            var answerRelevanceResult =
                await _answerRelevanceEvaluationService.EvaluateAsync(
                    testCase.Question,
                    generatedAnswer);

            // ==========================================
            // PARENT-CONTEXT EVALUATION
            // ==========================================

            // Step 8: Group selected children by ParentId
            var parentChunks = selectedChunks
                .Where(x => x.ParentId != Guid.Empty &&
                            !string.IsNullOrWhiteSpace(x.ParentText))
                .GroupBy(x => x.ParentId)
                .Select(group =>
                {
                    var first = group.First();

                    return new RetrievedChunk
                    {
                        DocumentId = first.DocumentId,
                        DocumentHash = first.DocumentHash,
                        FileName = first.FileName,
                        ChunkIndex = first.ParentChunkIndex,
                        ParentId = first.ParentId,
                        ParentChunkIndex = first.ParentChunkIndex,
                        ParentText = first.ParentText,
                        Text = first.ParentText,
                        Score = group.Max(x => x.Score)
                    };
                })
                .ToList();

            if (parentChunks.Count == 0)
            {
                throw new InvalidOperationException(
                    $"No valid parent chunks found for test case {testCase.Id}.");
            }

            Console.WriteLine(
                $"TestCase: {testCase.Id} | Child chunks: {selectedChunks.Count} | Parent chunks: {parentChunks.Count}");

            // Step 9: Generate answer using parent context
            var parentGeneratedAnswer =
                await _chatCompletionService.GenerateAnswerAsync(
                    testCase.Question,
                    parentChunks);

            stopwatch.Stop();

            var responseTimeMilliseconds =
                stopwatch.Elapsed.TotalMilliseconds;

            // Step 10: Prepare parent context
            var parentContextText = string.Join(
                "\n\n",
                parentChunks.Select(x => x.Text));

            // Step 11: Evaluate parent-context faithfulness
            var parentFaithfulnessResult =
                await _faithfulnessEvaluationService.EvaluateAsync(
                    testCase.Question,
                    parentContextText,
                    parentGeneratedAnswer);

            // Step 12: Evaluate parent-context answer relevance
            var parentAnswerRelevanceResult =
                await _answerRelevanceEvaluationService.EvaluateAsync(
                    testCase.Question,
                    parentGeneratedAnswer);

            // ==========================================
            // RETRIEVAL METRICS
            // ==========================================

            // Step 13: Calculate retrieval metrics
            var precision =
                _retrievalEvaluationService.CalculatePrecisionAtK(
                    selectedChunks,
                    testCase.ExpectedSourceFile,
                    testCase.ExpectedChunkIndexes);

            var recall =
                _retrievalEvaluationService.CalculateRecallAtK(
                    selectedChunks,
                    testCase.ExpectedSourceFile,
                    testCase.ExpectedChunkIndexes);

            // ==========================================
            // CREATE EVALUATION RESULT
            // ==========================================

            // Step 14: Create individual evaluation result
            var evaluationResult = new EvaluationResult
            {
                ResponseTimeMilliseconds = responseTimeMilliseconds,
                TestCaseId = testCase.Id,
                Question = testCase.Question,

                RetrievedChunkIndexes = selectedChunks
                    .Select(x => x.ChunkIndex)
                    .ToList(),

                PrecisionAtK = precision,
                RecallAtK = recall,
                RetrievedChunks = selectedChunks,

                // Child-context results
                GeneratedAnswer = generatedAnswer,
                IsFaithful = faithfulnessResult.IsFaithful,
                FaithfulnessReason = faithfulnessResult.Reason,
                IsAnswerRelevant = answerRelevanceResult.IsRelevant,
                AnswerRelevanceReason = answerRelevanceResult.Reason,

                // Parent-context results
                ParentGeneratedAnswer = parentGeneratedAnswer,
                ParentIsFaithful = parentFaithfulnessResult.IsFaithful,
                ParentFaithfulnessReason = parentFaithfulnessResult.Reason,
                ParentIsAnswerRelevant = parentAnswerRelevanceResult.IsRelevant,
                ParentAnswerRelevanceReason = parentAnswerRelevanceResult.Reason
            };

            // Step 15: Perform automatic failure analysis
            evaluationResult.FailureAnalysis =
                _failureAnalyzer.Analyze(evaluationResult);

            results.Add(evaluationResult);
        }

        // ==========================================
        // AGGREGATE EVALUATION REPORT
        // ==========================================

        // Step 16: Aggregate individual evaluation results
        var report = new AggregateEvaluationReport
        {
            TotalTestCases = results.Count,

            AverageResponseTimeMilliseconds = results.Count > 0 ? results.Average(x => x.ResponseTimeMilliseconds) : 0,

            AveragePrecisionAtK = results.Count > 0
                ? results.Average(x => x.PrecisionAtK)
                : 0,

            AverageRecallAtK = results.Count > 0
                ? results.Average(x => x.RecallAtK)
                : 0,

            RelevantAnswerCount = results.Count(x => x.IsAnswerRelevant),

            FailureCaseCount = results.Count(
                x => x.FailureAnalysis.HasFailure),

            FaithfulnessEvaluatedCount = results.Count(
                x => x.IsFaithful.HasValue),

            FaithfulAnswerCount = results.Count(
                x => x.IsFaithful == true),

            FaithfulnessRate = results.Any(x => x.IsFaithful.HasValue)
                ? results.Count(x => x.IsFaithful == true) * 100.0 /
                  results.Count(x => x.IsFaithful.HasValue)
                : 0,

            AnswerRelevanceRate = results.Count > 0
                ? results.Count(x => x.IsAnswerRelevant) * 100.0 / results.Count
                : 0,

            RetrievalPrecisionWarningCount = results
                .SelectMany(x => x.FailureAnalysis.Findings)
                .Count(x => x.Category == "Retrieval Precision"),

            RetrievalRecallWarningCount = results
                .SelectMany(x => x.FailureAnalysis.Findings)
                .Count(x => x.Category == "Retrieval Recall"),

            PassedCaseCount = results.Count(
                x => x.FailureAnalysis.Status == "Passed"),

            WarningCaseCount = results.Count(
                x => x.FailureAnalysis.Status == "Warning"),

            PassRate = results.Count > 0
                ? results.Count(x => x.FailureAnalysis.Status == "Passed")
                    * 100.0 / results.Count
                : 0,

            WarningRate = results.Count > 0
                ? results.Count(x => x.FailureAnalysis.Status == "Warning")
                    * 100.0 / results.Count
                : 0,

            FailureRate = results.Count > 0
                ? results.Count(x => x.FailureAnalysis.Status == "Failed")
                    * 100.0 / results.Count
                : 0,

            IndividualResults = results
        };

        return report;
    }
}
