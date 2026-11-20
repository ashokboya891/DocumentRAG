
using System.Text.Json;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class FaithfulnessEvaluationService
    : IFaithfulnessEvaluationService
{
    private readonly IChatCompletionService _chatCompletionService;

    public FaithfulnessEvaluationService(
        IChatCompletionService chatCompletionService)
    {
        _chatCompletionService = chatCompletionService;
    }

    public async Task<FaithfulnessResult> EvaluateAsync(
        string question,
        string context,
        string generatedAnswer)
    {
        var prompt = $$"""
            You are a strict faithfulness evaluator for a RAG application.

            Your task is to determine whether the generated answer
            is supported by the retrieved context.

            Rules:
            1. Use only the retrieved context as evidence.
            2. Mark faithful only when the factual claims in the
               answer are supported by the context.
            3. Mark unfaithful if the answer contradicts the context
               or introduces unsupported factual claims.
            4. Do not judge based on your own knowledge.
            5. Return only valid JSON. Do not include markdown.

            Question:
            {{question}}

            Retrieved Context:
            {{context}}

            Generated Answer:
            {{generatedAnswer}}

            Return exactly this JSON structure:
            {
                "isFaithful": true,
                "reason": "Explain your decision"
            }
            """;

        var response = await _chatCompletionService
            .GenerateCompletionAsync(prompt);

        var json = ExtractJson(response);

        var result = JsonSerializer.Deserialize<FaithfulnessResult>(
            json,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

        return result ?? throw new InvalidOperationException(
            "Unable to parse faithfulness evaluation response.");
    }

    private static string ExtractJson(string response)
    {
        var start = response.IndexOf('{');
        var end = response.LastIndexOf('}');

        if (start < 0 || end < start)
        {
            throw new InvalidOperationException(
                "Ollama did not return valid JSON.");
        }

        return response.Substring(start, end - start + 1);
    }
}
