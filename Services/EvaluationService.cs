using System.Diagnostics;
using System.Text.Json;
using DocumentRAG.Models;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

/// <summary>
/// Offline evaluation over Evaluation/rag-test-dataset.json, using the SAME
/// <see cref="RetrievalPipeline"/> that serves /documents/search.
///
/// For each question the candidate set is retrieved once, then every requested
/// reranking mode reranks that identical candidate set. This makes
/// Baseline vs LLM vs Cross-Encoder a controlled comparison and avoids
/// re-running retrieval for every mode.
/// </summary>
public class EvaluationService : IEvaluationService
{
    private readonly RetrievalPipeline _pipeline;
    private readonly IRetrievalEvaluationService _retrievalEvaluationService;
    private readonly IWebHostEnvironment _environment;
    private readonly IChatCompletionService _generator;
    private readonly IChatCompletionService _judge;
    private readonly IFaithfulnessEvaluationService _faithfulnessEvaluationService;
    private readonly IAnswerRelevanceEvaluationService _answerRelevanceEvaluationService;
    private readonly EvaluationFailureAnalyzer _failureAnalyzer;
    private readonly ILogger<EvaluationService> _logger;

    public EvaluationService(
        RetrievalPipeline pipeline,
        IRetrievalEvaluationService retrievalEvaluationService,
        IWebHostEnvironment environment,
        IChatCompletionService generator,
        [FromKeyedServices(LlmProviders.JudgeKey)] IChatCompletionService judge,
        IFaithfulnessEvaluationService faithfulnessEvaluationService,
        IAnswerRelevanceEvaluationService answerRelevanceEvaluationService,
        EvaluationFailureAnalyzer failureAnalyzer,
        ILogger<EvaluationService> logger)
    {
        _pipeline = pipeline;
        _retrievalEvaluationService = retrievalEvaluationService;
        _environment = environment;
        _generator = generator;
        _judge = judge;
        _faithfulnessEvaluationService = faithfulnessEvaluationService;
        _answerRelevanceEvaluationService = answerRelevanceEvaluationService;
        _failureAnalyzer = failureAnalyzer;
        _logger = logger;
    }

    public Task<AggregateEvaluationReport> EvaluateAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default)
        => RunAsync(request, [request.RerankingMode], cancellationToken);

    public Task<AggregateEvaluationReport> CompareAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default)
        => RunAsync(
            request,
            request.RerankingModes is { Count: > 0 } ? request.RerankingModes : [.. RerankingModes.All],
            cancellationToken);

    private async Task<AggregateEvaluationReport> RunAsync(
        EvaluationRequest request,
        IReadOnlyList<string> requestedModes,
        CancellationToken cancellationToken)
    {
        if (request.TopK <= 0)
            throw new ArgumentException("TopK must be greater than zero.");

        // Validates names and normalizes casing ("crossencoder" -> "CrossEncoder").
        var modes = requestedModes.Select(RerankingModes.Normalize).Distinct().ToList();

        var testCases = await LoadTestCasesAsync(request, cancellationToken);

        var settings = new RetrievalSettings
        {
            FinalTopK = request.TopK,
            CandidateK = request.CandidateK,
            RerankCandidateK = request.RerankCandidateK,
            EnableQueryRewriting = request.EnableQueryRewriting,
            UseKeywordSearch = request.UseKeywordSearch,
            UseParentContext = request.UseParentContext
        };

        var useParent = settings.UseParentContext ?? _pipeline.Options.UseParentContext;
        var results = new List<EvaluationResult>();
        var candidateLatencies = new List<double>();

        foreach (var testCase in testCases)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var retrievalTimer = Stopwatch.StartNew();
            var candidates = await _pipeline.RetrieveCandidatesAsync(testCase.Question, settings, cancellationToken);
            var retrievalMs = retrievalTimer.Elapsed.TotalMilliseconds;

            candidateLatencies.Add(retrievalMs);

            var candidateMetrics = _retrievalEvaluationService.Calculate(
                candidates.Candidates,
                testCase.ExpectedRelevantChunks,
                Math.Max(1, candidates.Candidates.Count));

            foreach (var mode in modes)
            {
                var result = await EvaluateModeAsync(
                    testCase, candidates, retrievalMs, candidateMetrics.RecallAtK,
                    mode, request, settings, useParent, cancellationToken);

                results.Add(result);

                _logger.LogInformation(
                    "Eval case {Id} [{Mode}]: P@{K}={P:F2} R@{K}={R:F2} MRR={Mrr:F2} candRecall={CR:F2} faithful={F} relevant={Rel} {Ms:F0} ms",
                    testCase.Id, mode, request.TopK, result.PrecisionAtK, request.TopK, result.RecallAtK,
                    result.MrrAtK, result.CandidateRecall, result.Answer?.IsFaithful,
                    result.Answer?.IsAnswerRelevant, result.ResponseTimeMilliseconds);
            }
        }

        var summaries = modes
            .Select(mode => Summarize(mode, results.Where(r => r.RerankingMode == mode).ToList()))
            .OrderByDescending(s => s.AverageRecallAtK)
            .ThenByDescending(s => s.MeanReciprocalRank)
            .ThenBy(s => s.ResponseLatency.AverageMs)
            .ToList();

        return new AggregateEvaluationReport
        {
            TotalTestCases = testCases.Count,
            GeneratorProvider = $"{_generator.ProviderName} ({_generator.ModelName})",
            JudgeProvider = $"{_judge.ProviderName} ({_judge.ModelName})",
            Settings = new Dictionary<string, object?>
            {
                ["TopK"] = request.TopK,
                ["CandidateK"] = settings.CandidateK ?? _pipeline.Options.CandidateK,
                ["RerankCandidateK"] = settings.RerankCandidateK ?? _pipeline.Options.RerankCandidateK,
                ["QueryRewriting"] = settings.EnableQueryRewriting ?? _pipeline.Options.EnableQueryRewriting,
                ["KeywordSearch"] = settings.UseKeywordSearch ?? true,
                ["ParentContext"] = useParent,
                ["Rrf"] = _pipeline.Options.Rrf,
                ["MinVectorScore"] = _pipeline.Options.MinVectorScore,
                ["RetrievalOnly"] = request.RetrievalOnly
            },
            Summaries = summaries,
            BestRetrievalMode = summaries.Count > 1 ? summaries[0].RerankingMode : null,
            CandidateRetrievalLatency = LatencyStats.From(candidateLatencies),
            IndividualResults = results
        };
    }

    private async Task<EvaluationResult> EvaluateModeAsync(
        EvaluationTestCase testCase,
        CandidateSet candidates,
        double retrievalMs,
        double candidateRecall,
        string mode,
        EvaluationRequest request,
        RetrievalSettings settings,
        bool useParent,
        CancellationToken cancellationToken)
    {
        var rerank = await _pipeline.RerankAsync(
            candidates,
            settings with { RerankingMode = mode },
            cancellationToken);

        var selected = rerank.Chunks;

        var metrics = _retrievalEvaluationService.Calculate(
            selected,
            testCase.ExpectedRelevantChunks,
            request.TopK);

        var result = new EvaluationResult
        {
            TestCaseId = testCase.Id,
            Question = testCase.Question,
            SearchQuery = candidates.SearchQuery,
            RerankingMode = mode,
            AppliedRerankingMode = rerank.AppliedMode,
            RerankFellBack = rerank.FellBack,
            RerankError = rerank.Error,
            RetrievedChunkIndexes = selected.Select(x => x.ChunkIndex).ToList(),
            RetrievedChunks = selected,
            PrecisionAtK = metrics.PrecisionAtK,
            RecallAtK = metrics.RecallAtK,
            HitRateAtK = metrics.HitRateAtK,
            MrrAtK = metrics.MrrAtK,
            NdcgAtK = metrics.NdcgAtK,
            CandidateRecall = candidateRecall,
            CandidateCount = candidates.Candidates.Count,
            RetrievalMilliseconds = Math.Round(retrievalMs, 1),
            RerankMilliseconds = Math.Round(rerank.ElapsedMilliseconds, 1),
            StageTimings = candidates.Timings
                .Where(t => !t.Key.StartsWith("Rerank:", StringComparison.Ordinal))
                .ToDictionary(t => t.Key, t => Math.Round(t.Value, 1))
        };

        result.StageTimings[$"Rerank:{mode}"] = result.RerankMilliseconds;

        if (!request.RetrievalOnly && selected.Count > 0)
        {
            result.Answer = await EvaluateAnswerAsync(
                testCase, selected, useParent, cancellationToken);

            if (request.CompareContextStrategies)
            {
                result.AlternateAnswer = await EvaluateAnswerAsync(
                    testCase, selected, !useParent, cancellationToken);
            }

            result.GenerationMilliseconds = Math.Round(result.Answer.GenerationMilliseconds, 1);
            result.StageTimings["Generation"] = result.GenerationMilliseconds;
        }

        result.ResponseTimeMilliseconds = Math.Round(
            result.RetrievalMilliseconds + result.RerankMilliseconds + result.GenerationMilliseconds, 1);

        result.FailureAnalysis = _failureAnalyzer.Analyze(
            result,
            testCase.ExpectedRelevantChunks.Count,
            request.TopK);

        return result;
    }

    private async Task<AnswerEvaluation> EvaluateAnswerAsync(
        EvaluationTestCase testCase,
        List<RetrievedChunk> selected,
        bool useParent,
        CancellationToken cancellationToken)
    {
        var context = _pipeline.BuildContext(
            selected,
            new RetrievalSettings { UseParentContext = useParent });

        var timer = Stopwatch.StartNew();

        var answer = await GenerateAnswerSafeAsync(testCase.Question, context, cancellationToken);

        var generationMs = timer.Elapsed.TotalMilliseconds;

        var contextWords = context.Sum(c => c.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length);

        // Never send an error message to the judges: a lenient judge can rate it
        // "faithful"/"correct" and silently inflate the metrics.
        if (AnswerHeuristics.IsGenerationFailure(answer))
        {
            return new AnswerEvaluation
            {
                ContextStrategy = useParent ? "Parent" : "Child",
                ContextChunkCount = context.Count,
                ContextWordCount = contextWords,
                GeneratedAnswer = answer,
                FaithfulnessReason = "Not evaluated: answer generation failed.",
                AnswerRelevanceReason = "Not evaluated: answer generation failed.",
                GenerationMilliseconds = generationMs
            };
        }

        var contextText = PromptTemplates.BuildContext(context);

        // Judges are independent; run them concurrently.
        var faithfulnessTask = _faithfulnessEvaluationService.EvaluateAsync(
            testCase.Question, contextText, answer, cancellationToken);

        var relevanceTask = _answerRelevanceEvaluationService.EvaluateAsync(
            testCase.Question, answer, testCase.ExpectedAnswer, cancellationToken);

        await Task.WhenAll(faithfulnessTask, relevanceTask);

        var faithfulness = faithfulnessTask.Result;
        var relevance = relevanceTask.Result;

        return new AnswerEvaluation
        {
            ContextStrategy = useParent ? "Parent" : "Child",
            ContextChunkCount = context.Count,
            ContextWordCount = contextWords,
            GeneratedAnswer = answer,
            IsAbstention = AnswerHeuristics.IsAbstention(answer),
            IsFaithful = faithfulness.IsFaithful,
            FaithfulnessScore = faithfulness.Score,
            UnsupportedClaims = faithfulness.UnsupportedClaims,
            FaithfulnessReason = faithfulness.Reason,
            IsAnswerRelevant = relevance.IsRelevant,
            IsAnswerCorrect = relevance.IsCorrect,
            AnswerRelevanceReason = relevance.Reason,
            GenerationMilliseconds = generationMs
        };
    }

    private async Task<string> GenerateAnswerSafeAsync(
        string question,
        List<RetrievedChunk> context,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _generator.GenerateAnswerAsync(question, context, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Answer generation failed during evaluation.");
            return $"{AnswerHeuristics.GenerationFailedPrefix} {ex.Message}]";
        }
    }

    private static ModeSummary Summarize(string mode, List<EvaluationResult> results)
    {
        var answers = results.Select(r => r.Answer).Where(a => a != null).Cast<AnswerEvaluation>().ToList();
        var alternates = results.Select(r => r.AlternateAnswer).Where(a => a != null).Cast<AnswerEvaluation>().ToList();

        return new ModeSummary
        {
            RerankingMode = mode,
            TestCases = results.Count,
            RerankFallbackCount = results.Count(r => r.RerankFellBack),

            AveragePrecisionAtK = Avg(results, r => r.PrecisionAtK),
            AverageRecallAtK = Avg(results, r => r.RecallAtK),
            HitRateAtK = Avg(results, r => r.HitRateAtK),
            MeanReciprocalRank = Avg(results, r => r.MrrAtK),
            AverageNdcgAtK = Avg(results, r => r.NdcgAtK),
            AverageCandidateRecall = Avg(results, r => r.CandidateRecall),

            FaithfulnessEvaluatedCount = answers.Count(a => a.IsFaithful.HasValue),
            FaithfulnessRate = Rate(answers, a => a.IsFaithful),
            AverageFaithfulnessScore = answers.Any(a => a.FaithfulnessScore.HasValue)
                ? Math.Round(answers.Where(a => a.FaithfulnessScore.HasValue).Average(a => a.FaithfulnessScore!.Value), 4)
                : null,
            AnswerRelevanceRate = Rate(answers, a => a.IsAnswerRelevant),
            AnswerCorrectnessRate = Rate(answers, a => a.IsAnswerCorrect),
            AbstentionRate = answers.Count > 0
                ? Math.Round(answers.Count(a => a.IsAbstention) * 100.0 / answers.Count, 2)
                : null,

            ChildContextFaithfulnessRate = Rate(alternates, a => a.IsFaithful),
            ChildContextAnswerRelevanceRate = Rate(alternates, a => a.IsAnswerRelevant),
            ChildContextAnswerCorrectnessRate = Rate(alternates, a => a.IsAnswerCorrect),

            ResponseLatency = LatencyStats.From(results.Select(r => r.ResponseTimeMilliseconds)),
            RerankLatency = LatencyStats.From(results.Select(r => r.RerankMilliseconds)),
            GenerationLatency = LatencyStats.From(answers.Select(a => a.GenerationMilliseconds)),

            PassedCaseCount = results.Count(r => r.FailureAnalysis.Status == "Passed"),
            WarningCaseCount = results.Count(r => r.FailureAnalysis.Status == "Warning"),
            FailureCaseCount = results.Count(r => r.FailureAnalysis.Status == "Failed"),
            PassRate = results.Count > 0
                ? Math.Round(results.Count(r => r.FailureAnalysis.Status == "Passed") * 100.0 / results.Count, 2)
                : 0
        };
    }

    private static double Avg(List<EvaluationResult> results, Func<EvaluationResult, double> selector) =>
        results.Count > 0 ? Math.Round(results.Average(selector), 4) : 0;

    /// <summary>Percentage of evaluated (non-null) judgements that are true; null when none were evaluated.</summary>
    private static double? Rate(List<AnswerEvaluation> answers, Func<AnswerEvaluation, bool?> selector)
    {
        var evaluated = answers.Select(selector).Where(v => v.HasValue).ToList();

        return evaluated.Count > 0
            ? Math.Round(evaluated.Count(v => v == true) * 100.0 / evaluated.Count, 2)
            : null;
    }

    private async Task<List<EvaluationTestCase>> LoadTestCasesAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken)
    {
        var datasetPath = Path.Combine(_environment.ContentRootPath, "Evaluation", "rag-test-dataset.json");

        var json = await File.ReadAllTextAsync(datasetPath, cancellationToken);

        var testCases = JsonSerializer.Deserialize<List<EvaluationTestCase>>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];

        if (request.TestCaseIds is { Count: > 0 })
            testCases = testCases.Where(x => request.TestCaseIds.Contains(x.Id)).ToList();

        return testCases;
    }
}
