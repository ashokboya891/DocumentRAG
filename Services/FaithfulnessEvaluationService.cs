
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
        if (string.IsNullOrWhiteSpace(context))
        {
            return new FaithfulnessResult
            {
                IsFaithful = null,
                Reason = "Faithfulness could not be evaluated because no context was retrieved."
            };
        }

        var prompt = $$"""
            You are a strict faithfulness evaluator for a RAG application.

            Determine whether the generated answer is supported by
            the retrieved context.

            Rules:
            1. Use only the retrieved context as evidence.
            2. Mark faithful only when factual claims are supported.
            3. Mark unfaithful if claims contradict the context
               or introduce unsupported facts.
            4. Do not use your own knowledge.
            5. Return only valid JSON. No markdown.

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

        Console.WriteLine("========== FAITHFULNESS RAW RESPONSE ==========");
        Console.WriteLine(response);
        Console.WriteLine("================================================");

        try
        {
            if (string.IsNullOrWhiteSpace(response))
            {
                throw new JsonException("Ollama returned an empty response.");
            }

            var start = response.IndexOf('{');
            var end = response.LastIndexOf('}');

            Console.WriteLine($"Response length: {response.Length}");
            Console.WriteLine($"Opening brace index: {start}");
            Console.WriteLine($"Closing brace index: {end}");

            if (start < 0 || end <= start)
            {
                throw new JsonException("No valid JSON object found.");
            }

            var json = response.Substring(start, end - start + 1);

            var result = JsonSerializer.Deserialize<FaithfulnessResult>(
                json,
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

            if (result == null ||
                string.IsNullOrWhiteSpace(result.Reason))
            {
                throw new JsonException(
                    "Faithfulness response is incomplete.");
            }

            return result;
        }
        catch (JsonException ex)
        {
            Console.WriteLine(
                $"Faithfulness evaluation parsing failed: {ex.Message}");

            return new FaithfulnessResult
            {
                IsFaithful = null,
                Reason = "Faithfulness could not be evaluated because Ollama returned an invalid response."
            };
        }
    }
}
