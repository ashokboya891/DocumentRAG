
using System.Text.Json;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class AnswerRelevanceEvaluationService
    : IAnswerRelevanceEvaluationService
{
    private readonly IChatCompletionService _chatCompletionService;

    public AnswerRelevanceEvaluationService(
        IChatCompletionService chatCompletionService)
    {
        _chatCompletionService = chatCompletionService;
    }

    public async Task<AnswerRelevanceResult> EvaluateAsync(
        string question,
        string generatedAnswer)
    {
        var prompt = $$"""
            You are a strict answer relevance evaluator
            for a RAG application.

            Your task is to determine whether the generated
            answer directly addresses the user's question.

            Rules:
            1. Focus only on whether the answer addresses
               the question.
            2. Mark relevant if the answer directly answers
               the question.
            3. Mark not relevant if the answer discusses
               a different topic or does not answer the question.
            4. Do not judge whether the answer is factually
               correct or supported by documents.
            5. Do not mark an answer irrelevant just because
               it is short.
            6. Return only valid JSON. Do not include markdown.

            Question:
            {{question}}

            Generated Answer:
            {{generatedAnswer}}

            Return exactly this JSON structure:
            {
                "isRelevant": true,
                "reason": "Explain your decision"
            }
            """;

        var response = await _chatCompletionService
            .GenerateCompletionAsync(prompt);

        // Temporary debugging
        Console.WriteLine("========== OLLAMA RESPONSE ==========");
        Console.WriteLine(response);
        Console.WriteLine("=====================================");

        var json = ExtractJson(response);

        var result =
            JsonSerializer.Deserialize<AnswerRelevanceResult>(
                json,
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

        return result ?? throw new InvalidOperationException(
            "Unable to parse answer relevance evaluation response.");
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
