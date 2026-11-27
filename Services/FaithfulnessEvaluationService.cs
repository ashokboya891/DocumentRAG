using DocumentRAG.Models;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

/// <summary>
/// Claim-level faithfulness judge: the answer is split into factual claims and each
/// claim is checked against the context. Gives a graded score (supported / total)
/// instead of a single yes/no, which is far more useful when comparing strategies.
/// </summary>
public class FaithfulnessEvaluationService : IFaithfulnessEvaluationService
{
    private readonly IChatCompletionService _judge;
    private readonly ILogger<FaithfulnessEvaluationService> _logger;

    public FaithfulnessEvaluationService(
        [FromKeyedServices(LlmProviders.JudgeKey)] IChatCompletionService judge,
        ILogger<FaithfulnessEvaluationService> logger)
    {
        _judge = judge;
        _logger = logger;
    }

    public async Task<FaithfulnessResult> EvaluateAsync(
        string question,
        string context,
        string generatedAnswer,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(context))
        {
            return new FaithfulnessResult
            {
                Reason = "Faithfulness could not be evaluated because no context was retrieved."
            };
        }

        // An explicit "not found" makes no claims, so it cannot be unfaithful.
        // Whether abstaining was correct is measured by answer relevance/correctness.
        if (AnswerHeuristics.IsAbstention(generatedAnswer))
        {
            return new FaithfulnessResult
            {
                IsFaithful = true,
                Score = 1,
                Reason = "The answer abstained (no factual claims)."
            };
        }

        var prompt = $$"""
            You are a strict faithfulness evaluator for a retrieval-augmented QA system.

            Task:
            1. Break the GENERATED ANSWER into its individual factual claims
               (ignore citation markers like [1]).
            2. For each claim decide whether the CONTEXT explicitly supports it.
               A claim is unsupported if it adds details, numbers, conditions or
               recommendations that the context does not state, or contradicts it.
            3. Use only the context as evidence. Do not use outside knowledge.

            QUESTION:
            {{question}}

            CONTEXT:
            {{context}}

            GENERATED ANSWER:
            {{generatedAnswer}}

            Return ONLY this JSON:
            {
              "claims": [ { "claim": "short claim text", "supported": true } ],
              "reason": "one-sentence summary"
            }
            """;

        string response;

        try
        {
            response = await _judge.GenerateCompletionAsync(
                prompt,
                CompletionOptions.Json(maxTokens: 900),
                cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Faithfulness judge call failed.");
            return new FaithfulnessResult { Reason = $"Judge call failed: {ex.Message}" };
        }

        var parsed = JsonExtraction.TryDeserialize<JudgeResponse>(response);

        if (parsed?.Claims == null || parsed.Claims.Count == 0)
        {
            // Accept the simpler legacy shape {"isFaithful": bool, "reason": "..."}.
            var legacy = JsonExtraction.TryDeserialize<FaithfulnessResult>(response);

            if (legacy?.IsFaithful != null)
            {
                legacy.Score ??= legacy.IsFaithful == true ? 1 : 0;
                return legacy;
            }

            _logger.LogWarning("Faithfulness judge returned unparseable output: {Response}", response);

            return new FaithfulnessResult
            {
                Reason = "Faithfulness could not be evaluated because the judge returned an invalid response."
            };
        }

        var supported = parsed.Claims.Count(c => c.Supported);
        var unsupported = parsed.Claims.Where(c => !c.Supported).Select(c => c.Claim).ToList();

        return new FaithfulnessResult
        {
            IsFaithful = unsupported.Count == 0,
            Score = Math.Round((double)supported / parsed.Claims.Count, 3),
            UnsupportedClaims = unsupported,
            Reason = string.IsNullOrWhiteSpace(parsed.Reason)
                ? $"{supported}/{parsed.Claims.Count} claims supported."
                : parsed.Reason
        };
    }

    private class JudgeResponse
    {
        public List<ClaimVerdict>? Claims { get; set; }

        public string? Reason { get; set; }
    }

    private class ClaimVerdict
    {
        public string Claim { get; set; } = string.Empty;

        public bool Supported { get; set; }
    }
}

public static class AnswerHeuristics
{
    private static readonly string[] AbstentionPhrases =
    [
        "could not find this information",
        "not available in the provided",
        "does not contain information",
        "do not contain information",
        "no mention of",
        "not mentioned in",
        "does not mention",
        "do not mention",
        "no information about",
        "no information on"
    ];

    /// <summary>
    /// True only when the answer is essentially just a "not found" statement.
    /// A real answer that merely ends with "...could not find X" still makes claims
    /// and must be judged for faithfulness.
    /// </summary>
    public static bool IsAbstention(string? answer)
    {
        if (string.IsNullOrWhiteSpace(answer))
            return false;

        var trimmed = answer.Trim();

        return trimmed.Length <= 160 &&
               AbstentionPhrases.Any(p => trimmed.Contains(p, StringComparison.OrdinalIgnoreCase));
    }

    public const string GenerationFailedPrefix = "[generation failed:";

    public static bool IsGenerationFailure(string? answer) =>
        answer?.StartsWith(GenerationFailedPrefix, StringComparison.Ordinal) == true;
}
