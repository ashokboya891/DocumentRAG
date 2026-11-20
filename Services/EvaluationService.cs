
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

    public EvaluationService(
        IEmbeddingService embeddingService,
        IQdrantService qdrantService,
        IRetrievalEvaluationService retrievalEvaluationService,
        IWebHostEnvironment environment,
        IChatCompletionService chatCompletionService,
        IFaithfulnessEvaluationService faithfulnessEvaluationService)
    {
        _embeddingService = embeddingService;
        _qdrantService = qdrantService;
        _retrievalEvaluationService = retrievalEvaluationService;
        _environment = environment;
        _chatCompletionService = chatCompletionService;
        _faithfulnessEvaluationService = faithfulnessEvaluationService;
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
            var embeddings =
                await _embeddingService.GenerateEmbeddingsAsync(
                    [testCase.Question]);

            if (embeddings.Length == 0 || embeddings[0].Length == 0)
                throw new InvalidOperationException(
                    $"Embedding generation failed for test case {testCase.Id}.");

            var retrievedChunks =
                await _qdrantService.SearchSimilarChunksAsync(
                    embeddings[0],
                    request.TopK);
            var generatedAnswer =
                   await _chatCompletionService.GenerateAnswerAsync(testCase.Question, retrievedChunks);

            var contextText = string.Join("\n\n", retrievedChunks.Select(x => x.Text));
            var faithfulnessResult =
            await _faithfulnessEvaluationService.EvaluateAsync(
        testCase.Question,
        contextText,
        generatedAnswer);

            var precision =
                _retrievalEvaluationService.CalculatePrecisionAtK(
                    retrievedChunks,
                    testCase.ExpectedSourceFile,
                    testCase.ExpectedChunkIndexes);

            var recall =
                _retrievalEvaluationService.CalculateRecallAtK(
                    retrievedChunks,
                    testCase.ExpectedSourceFile,
                    testCase.ExpectedChunkIndexes);

            results.Add(new EvaluationResult
            {
                TestCaseId = testCase.Id,
                Question = testCase.Question,
                RetrievedChunkIndexes = retrievedChunks
                    .Select(x => x.ChunkIndex)
                    .ToList(),
                PrecisionAtK = precision,
                RecallAtK = recall,
                RetrievedChunks = retrievedChunks,
                GeneratedAnswer = generatedAnswer,
                IsFaithful = faithfulnessResult.IsFaithful,
                FaithfulnessReason = faithfulnessResult.Reason
            });
        }

        // Aggregate individual evaluation results

        var report = new AggregateEvaluationReport
        {
            TotalTestCases = results.Count,

            AveragePrecisionAtK = results.Count > 0
                ? results.Average(x => x.PrecisionAtK)
                : 0,

            AverageRecallAtK = results.Count > 0
                ? results.Average(x => x.RecallAtK)
                : 0,

            IndividualResults = results
        };

        return report;
    }

    //public async Task<List<EvaluationResult>> EvaluateAsync(
    //    EvaluationRequest request)
    //{
    //    var datasetPath = Path.Combine(
    //        _environment.ContentRootPath,
    //        "Evaluation",
    //        "rag-test-dataset.json");

    //    var json = await File.ReadAllTextAsync(datasetPath);

    //    var testCases =
    //        JsonSerializer.Deserialize<List<EvaluationTestCase>>(
    //            json,
    //            new JsonSerializerOptions
    //            {
    //                PropertyNameCaseInsensitive = true
    //            }) ?? [];

    //    if (request.TestCaseIds is not null)
    //    {
    //        testCases = testCases
    //            .Where(x => request.TestCaseIds.Contains(x.Id))
    //            .ToList();
    //    }

    //    var results = new List<EvaluationResult>();

    //    foreach (var testCase in testCases)
    //    {
    //        var embeddings =
    //            await _embeddingService.GenerateEmbeddingsAsync(
    //                [testCase.Question]);

    //        if (embeddings.Length == 0 || embeddings[0].Length == 0)
    //            throw new InvalidOperationException(
    //                $"Embedding generation failed for test case {testCase.Id}.");

    //        var retrievedChunks =
    //            await _qdrantService.SearchSimilarChunksAsync(
    //                embeddings[0],
    //                request.TopK);

    //        var precision =
    //            _retrievalEvaluationService.CalculatePrecisionAtK(
    //                retrievedChunks,
    //                testCase.ExpectedSourceFile,
    //                testCase.ExpectedChunkIndexes);

    //        var recall =
    //            _retrievalEvaluationService.CalculateRecallAtK(
    //                retrievedChunks,
    //                testCase.ExpectedSourceFile,
    //                testCase.ExpectedChunkIndexes);

    //        results.Add(new EvaluationResult
    //        {
    //            TestCaseId = testCase.Id,
    //            Question = testCase.Question,
    //            RetrievedChunkIndexes = retrievedChunks
    //                .Select(x => x.ChunkIndex)
    //                .ToList(),
    //            PrecisionAtK = precision,
    //            RecallAtK = recall,
    //            RetrievedChunks = retrievedChunks
    //        });
    //    }

    //    return results;
    //}
}
