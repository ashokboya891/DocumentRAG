using DocumentRAG.Models;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

/// <summary>
/// Judges whether the answer addresses the question (relevance) and, when an expected
/// answer is available, whether it agrees with it (correctness). One call for both.
/// Never throws on a bad judge response: it reports "not evaluated" instead, so one
/// malformed output can no longer abort the whole evaluation run.
/// </summary>
public class AnswerRelevanceEvaluationService : IAnswerRelevanceEvaluationService
{
    private readonly IChatCompletionService _judge;
    private readonly ILogger<AnswerRelevanceEvaluationService> _logger;

    public AnswerRelevanceEvaluationService(
        [FromKeyedServices(LlmProviders.JudgeKey)] IChatCompletionService judge,
        ILogger<AnswerRelevanceEvaluationService> logger)
    {
        _judge = judge;
        _logger = logger;
    }

    public async Task<AnswerRelevanceResult> EvaluateAsync(
        string question,
        string generatedAnswer,
        string? expectedAnswer = null,
        CancellationToken cancellationToken = default)
    {
        var hasExpected = !string.IsNullOrWhiteSpace(expectedAnswer);

        var expectedSection = hasExpected
            ? $"""

               REFERENCE ANSWER (ground truth):
               {expectedAnswer}
               """
            : string.Empty;

        var correctnessRule = hasExpected
            ? """
              - "isCorrect": true if the generated answer conveys the same key facts as the
                reference answer (wording may differ; extra correct detail is fine);
                false if it misses the key fact, contradicts it, or says the information
                was not found.
              """
            : """
              - "isCorrect": null (no reference answer provided).
              """;

        var prompt = $$"""
            You are a strict evaluator for a document question-answering system.

            QUESTION:
            {{question}}

            GENERATED ANSWER:
            {{generatedAnswer}}
            {{expectedSection}}

            Decide:
            - "isRelevant": true if the answer directly addresses what the question asks.
              Short answers can be relevant. An answer that only says the information was
              not found is NOT relevant. Do not judge factual accuracy here.
            {{correctnessRule}}

            Return ONLY this JSON:
            { "isRelevant": true, "isCorrect": true, "reason": "one sentence" }
            """;

        string response;

        try
        {
            response = await _judge.GenerateCompletionAsync(
                prompt,
                CompletionOptions.Json(maxTokens: 300),
                cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Answer relevance judge call failed.");
            return new AnswerRelevanceResult { Reason = $"Judge call failed: {ex.Message}" };
        }

        var result = JsonExtraction.TryDeserialize<AnswerRelevanceResult>(response);

        if (result?.IsRelevant == null)
        {
            _logger.LogWarning("Answer relevance judge returned unparseable output: {Response}", response);

            return new AnswerRelevanceResult
            {
                Reason = "Answer relevance could not be evaluated because the judge returned an invalid response."
            };
        }

        if (!hasExpected)
            result.IsCorrect = null;

        return result;
    }
}
