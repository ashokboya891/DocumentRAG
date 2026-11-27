using System.Net.Http.Json;
using System.Text.Json.Serialization;
using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class OllamaChatService : IChatCompletionService
{
    private readonly HttpClient _httpClient;

    public OllamaChatService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<string> GenerateAnswerAsync(
        string question,
        List<RetrievedChunk> context)
    {
        Console.WriteLine("========== PARENT CONTEXT SENT TO OLLAMA ==========");

        foreach (var chunk in context)
        {
            Console.WriteLine($"File: {chunk.FileName}");
            Console.WriteLine($"Parent Chunk Index: {chunk.ParentChunkIndex}");
            Console.WriteLine($"Parent ID: {chunk.ParentId}");
            Console.WriteLine($"Context Length: {chunk.Text.Length}");
            Console.WriteLine($"Context: {chunk.Text}");
            Console.WriteLine("----------------------------------------");
        }

        Console.WriteLine("====================================================");

        var contextText = string.Join(
            "\n\n",
            context.Select((chunk, index) =>
                $"Source {index + 1}:\n{chunk.Text}"));

        var prompt = $"""
            You are a helpful document assistant.

            Answer the user's question using ONLY the provided context.

            Rules:
            1. Do not invent information.
            2. If the answer is not available in the context, say:
               "I could not find this information in the uploaded documents."
            3. Give a clear and concise answer.
            4. Do not mention information that is not supported by the context.

            Context:
            {contextText}

            User Question:
            {question}

            Answer:
            """;

        var request = new
        {
            model = "gemma3:4b",
            messages = new[]
            {
                new
                {
                    role = "user",
                    content = prompt
                }
            },
            stream = false
        };

        var response = await _httpClient.PostAsJsonAsync(
            "api/chat",
            request);

        response.EnsureSuccessStatusCode();

        var result = await response.Content
            .ReadFromJsonAsync<OllamaChatResponse>();

        return result?.Message?.Content
            ?? "Unable to generate an answer.";
    }

    public async Task<string> GenerateCompletionAsync(string prompt)
    {
        var request = new
        {
            model = "gemma3:4b",
            messages = new[]
            {
            new
            {
                role = "user",
                content = prompt
            }
        },
            stream = false,

            // Ask Ollama to return valid JSON.
            format = "json",

            options = new
            {
                temperature = 0,
                num_predict = 300
            }
        };

        Console.WriteLine("Ollama completion: request started");

        var response = await _httpClient.PostAsJsonAsync(
            "api/chat",
            request);

        Console.WriteLine("Ollama completion: response received");

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync();

            Console.WriteLine($"Ollama URL: {response.RequestMessage?.RequestUri}");
            Console.WriteLine($"HTTP Status: {(int)response.StatusCode}");
            Console.WriteLine($"Error Response: {errorBody}");

            throw new HttpRequestException(
                $"Ollama request failed: {(int)response.StatusCode} - {errorBody}");
        }

        var result = await response.Content
            .ReadFromJsonAsync<OllamaChatResponse>();

        Console.WriteLine("Ollama completion: result generated");

        var content = result?.Message?.Content ?? string.Empty;

        Console.WriteLine("========== OLLAMA COMPLETION OUTPUT ==========");
        Console.WriteLine(content);
        Console.WriteLine("==============================================");

        return content;
    }

    private class OllamaChatResponse
    {
        [JsonPropertyName("message")]
        public OllamaMessage? Message { get; set; }
    }

    private class OllamaMessage
    {
        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;
    }
}