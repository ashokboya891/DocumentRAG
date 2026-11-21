
using System.Text.Json;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Services.Interfaces;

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

    public EvaluationService(
        IEmbeddingService embeddingService,
        IQdrantService qdrantService,
        IRetrievalEvaluationService retrievalEvaluationService,
        IWebHostEnvironment environment,
        IChatCompletionService chatCompletionService,
        IFaithfulnessEvaluationService faithfulnessEvaluationService,
        IAnswerRelevanceEvaluationService answerRelevanceEvaluationService,
        EvaluationFailureAnalyzer failureAnalyzer,
        IRerankingService rerankingService)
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
    }

    public async Task<AggregateEvaluationReport> EvaluateAsync(
        EvaluationRequest request)
    {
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
            // Step 1: Generate question embedding
            var embeddings =
                await _embeddingService.GenerateEmbeddingsAsync(
                    [testCase.Question]);

            if (embeddings.Length == 0 || embeddings[0].Length == 0)
                throw new InvalidOperationException(
                    $"Embedding generation failed for test case {testCase.Id}.");

            // Step 2: Retrieve more candidate chunks from Qdrant
            var candidateK = Math.Max(request.TopK * 3, request.TopK);

            var retrievedChunks =
                await _qdrantService.SearchSimilarChunksAsync(
                    embeddings[0],
                    candidateK);

            Console.WriteLine(
                $"TestCase: {testCase.Id} | Qdrant candidates: {retrievedChunks.Count}");

            var rerankedChunks =
                await _rerankingService.RerankAsync(
                    testCase.Question,
                    retrievedChunks,
                    request.TopK);

            Console.WriteLine(
                $"TestCase: {testCase.Id} | Reranked chunks: {rerankedChunks.Count}");

            // Step 4: Generate answer using reranked chunks
            var generatedAnswer =
                await _chatCompletionService.GenerateAnswerAsync(
                    testCase.Question,
                    rerankedChunks);

            // Step 5: Prepare context from reranked chunks
            var contextText = string.Join(
                "\n\n",
                rerankedChunks.Select(x => x.Text));

            // Step 6: Evaluate faithfulness
            var faithfulnessResult =
                await _faithfulnessEvaluationService.EvaluateAsync(
                    testCase.Question,
                    contextText,
                    generatedAnswer);

            // Step 7: Evaluate answer relevance
            var answerRelevanceResult =
                await _answerRelevanceEvaluationService.EvaluateAsync(
                    testCase.Question,
                    generatedAnswer);

            // Step 8: Calculate retrieval metrics on reranked results
            var precision =
                _retrievalEvaluationService.CalculatePrecisionAtK(
                    rerankedChunks,
                    testCase.ExpectedSourceFile,
                    testCase.ExpectedChunkIndexes);

            var recall =
                _retrievalEvaluationService.CalculateRecallAtK(
                    rerankedChunks,
                    testCase.ExpectedSourceFile,
                    testCase.ExpectedChunkIndexes);

            // Step 9: Create individual evaluation result
            var evaluationResult = new EvaluationResult
            {
                TestCaseId = testCase.Id,
                Question = testCase.Question,

                RetrievedChunkIndexes = rerankedChunks
                    .Select(x => x.ChunkIndex)
                    .ToList(),

                PrecisionAtK = precision,
                RecallAtK = recall,
                RetrievedChunks = rerankedChunks,
                GeneratedAnswer = generatedAnswer,

                IsFaithful = faithfulnessResult.IsFaithful,
                FaithfulnessReason = faithfulnessResult.Reason,

                IsAnswerRelevant = answerRelevanceResult.IsRelevant,
                AnswerRelevanceReason = answerRelevanceResult.Reason
            };

            // Step 10: Perform automatic failure analysis
            evaluationResult.FailureAnalysis =
                _failureAnalyzer.Analyze(evaluationResult);

            results.Add(evaluationResult);
        }

        // Step 11: Aggregate individual evaluation results
        var report = new AggregateEvaluationReport
        {
            TotalTestCases = results.Count,

            AveragePrecisionAtK = results.Count > 0
                ? results.Average(x => x.PrecisionAtK)
                : 0,

            AverageRecallAtK = results.Count > 0
                ? results.Average(x => x.RecallAtK)
                : 0,

            RelevantAnswerCount = results.Count(x => x.IsAnswerRelevant),

            FailureCaseCount = results.Count(
                x => x.FailureAnalysis.HasFailure),

            FaithfulnessEvaluatedCount = results.Count(x => x.IsFaithful.HasValue),

            FaithfulAnswerCount = results.Count(x => x.IsFaithful == true),

            FaithfulnessRate = results.Any(x => x.IsFaithful.HasValue)
                ? results.Count(x => x.IsFaithful == true) * 100.0 /
                 results.Count(x => x.IsFaithful.HasValue): 0,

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
