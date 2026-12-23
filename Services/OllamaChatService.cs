using System.Net.Http.Json;
using System.Text.Json.Serialization;
using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Observability;
using DocumentRAG.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services;

public class OllamaChatService : IChatCompletionService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<OllamaChatService> _logger;
    private readonly string _model;
    private readonly string _keepAlive;

    public OllamaChatService(
        HttpClient httpClient,
        IOptions<LlmOptions> options,
        ILogger<OllamaChatService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        _model = options.Value.Ollama.ChatModel;
        _keepAlive = options.Value.Ollama.KeepAlive;
    }

    public string ProviderName => LlmProviders.Ollama;

    public string ModelName => _model;

    public Task<string> GenerateAnswerAsync(
        string question,
        List<RetrievedChunk> context,
        CancellationToken cancellationToken = default)
    {
        _logger.LogDebug(
            "Generating answer with {Model} over {Count} context chunks ({Words} words).",
            _model,
            context.Count,
            context.Sum(c => c.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length));

        return SendAsync(
            PromptTemplates.BuildAnswerUserPrompt(question, context),
            new CompletionOptions
            {
                JsonOutput = false,
                MaxTokens = 600,
                Temperature = 0.1,
                SystemPrompt = PromptTemplates.AnswerSystemPrompt
            },
            cancellationToken,
            fallback: "Unable to generate an answer.");
    }

    public Task<string> GenerateCompletionAsync(
        string prompt,
        CompletionOptions? options = null,
        CancellationToken cancellationToken = default)
        => SendAsync(prompt, options ?? CompletionOptions.Json(), cancellationToken, fallback: string.Empty);

    private async Task<string> SendAsync(
        string prompt,
        CompletionOptions options,
        CancellationToken cancellationToken,
        string fallback)
    {
        var messages = new List<object>();

        if (!string.IsNullOrWhiteSpace(options.SystemPrompt))
            messages.Add(new { role = "system", content = options.SystemPrompt });

        messages.Add(new { role = "user", content = prompt });

        var request = new Dictionary<string, object?>
        {
            ["model"] = _model,
            ["messages"] = messages,
            ["stream"] = false,
            ["keep_alive"] = _keepAlive,
            ["options"] = new
            {
                temperature = options.Temperature,
                num_predict = options.MaxTokens
            }
        };

        // Only force JSON when the caller expects JSON. Forcing it for prose
        // (query rewriting, classification) breaks those callers.
        if (options.JsonOutput)
            request["format"] = "json";

        // Stage 9: a "chat <model>" span with the token counts Ollama reports. Never the prompt or the answer.
        using var llmCall = Telemetry.StartLlmCall(ProviderName, _model);
        OllamaChatResponse? result;

        try
        {
            var response = await _httpClient.PostAsJsonAsync("api/chat", request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);

                throw new HttpRequestException(
                    $"Ollama request failed: {(int)response.StatusCode} - {errorBody}");
            }

            result = await response.Content
                .ReadFromJsonAsync<OllamaChatResponse>(cancellationToken);

            // Where generation time went, as span attributes (ms): model load, reading the prompt, writing.
            llmCall.Activity?.SetTag("ollama.load_ms", Math.Round((result?.LoadDuration ?? 0) / 1e6));
            llmCall.Activity?.SetTag("ollama.prompt_eval_ms", Math.Round((result?.PromptEvalDuration ?? 0) / 1e6));
            llmCall.Activity?.SetTag("ollama.eval_ms", Math.Round((result?.EvalDuration ?? 0) / 1e6));

            llmCall.Succeeded(result?.PromptEvalCount, result?.EvalCount,
                string.IsNullOrWhiteSpace(result?.Message?.Content) ? "empty" : "ok");
        }
        catch (Exception ex)
        {
            llmCall.Failed(ex);
            throw;
        }

        var content = result?.Message?.Content;

        if (result != null)
        {
            // Where generation time goes: model load, reading the prompt, writing the answer.
            _logger.LogInformation(
                "Ollama {Model}: load {Load:F0} ms, prompt {PromptTokens} tok in {PromptMs:F0} ms, output {OutputTokens} tok in {OutputMs:F0} ms.",
                _model,
                result.LoadDuration / 1e6,
                result.PromptEvalCount,
                result.PromptEvalDuration / 1e6,
                result.EvalCount,
                result.EvalDuration / 1e6);
        }

        // Length only: model output can repeat document text (Stage 9 security rule).
        _logger.LogDebug("Ollama output: {Length} characters.", content?.Length ?? 0);

        return string.IsNullOrWhiteSpace(content) ? fallback : content.Trim();
    }

    private class OllamaChatResponse
    {
        [JsonPropertyName("message")]
        public OllamaMessage? Message { get; set; }

        // Durations are in nanoseconds.
        [JsonPropertyName("load_duration")]
        public long LoadDuration { get; set; }

        [JsonPropertyName("prompt_eval_count")]
        public int PromptEvalCount { get; set; }

        [JsonPropertyName("prompt_eval_duration")]
        public long PromptEvalDuration { get; set; }

        [JsonPropertyName("eval_count")]
        public int EvalCount { get; set; }

        [JsonPropertyName("eval_duration")]
        public long EvalDuration { get; set; }
    }

    private class OllamaMessage
    {
        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;
    }
}
