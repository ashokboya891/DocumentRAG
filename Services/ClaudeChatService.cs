using System.Text;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Observability;
using DocumentRAG.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services;

/// <summary>
/// Claude provider using the official Anthropic C# SDK.
/// Uses the beta Messages endpoint only to enable server-side refusal fallbacks.
/// </summary>
public class ClaudeChatService : IChatCompletionService
{
    private const string FallbackBeta = "server-side-fallback-2026-07-01";

    private const string JsonInstruction =
        "Respond with a single valid JSON object only. No markdown, no code fences, no text before or after the JSON.";

    private readonly AnthropicClient _client;
    private readonly ClaudeOptions _options;
    private readonly ILogger<ClaudeChatService> _logger;

    public ClaudeChatService(
        AnthropicClient client,
        IOptions<LlmOptions> options,
        ILogger<ClaudeChatService> logger)
    {
        _client = client;
        _options = options.Value.Claude;
        _logger = logger;
    }

    public string ProviderName => LlmProviders.Claude;

    public string ModelName => _options.Model;

    public async Task<string> GenerateAnswerAsync(
        string question,
        List<RetrievedChunk> context,
        CancellationToken cancellationToken = default)
    {
        var answer = await SendAsync(
            PromptTemplates.BuildAnswerUserPrompt(question, context),
            new CompletionOptions
            {
                JsonOutput = false,
                MaxTokens = _options.MaxTokens,
                SystemPrompt = PromptTemplates.AnswerSystemPrompt
            },
            cancellationToken);

        return string.IsNullOrWhiteSpace(answer)
            ? "Unable to generate an answer."
            : answer;
    }

    public Task<string> GenerateCompletionAsync(
        string prompt,
        CompletionOptions? options = null,
        CancellationToken cancellationToken = default)
        => SendAsync(prompt, options ?? CompletionOptions.Json(), cancellationToken);

    private async Task<string> SendAsync(
        string prompt,
        CompletionOptions options,
        CancellationToken cancellationToken)
    {
        var system = options.SystemPrompt;

        if (options.JsonOutput)
        {
            system = string.IsNullOrWhiteSpace(system)
                ? JsonInstruction
                : $"{system}\n\n{JsonInstruction}";
        }

        // Thinking is always on for current Opus models; output tokens include it,
        // so leave generous headroom above the caller's visible-output budget.
        var maxTokens = Math.Max(options.MaxTokens, 1024) + 2048;

        var parameters = new MessageCreateParams
        {
            Model = _options.Model,
            MaxTokens = maxTokens,
            Betas = [FallbackBeta],
            Fallbacks = new Default(),
            OutputConfig = new BetaOutputConfig { Effort = ParseEffort(_options.Effort) },
            Messages = [new BetaUserMessageParam { Content = prompt }],
        };

        if (!string.IsNullOrWhiteSpace(system))
            parameters = parameters with { System = system };

        // Stage 9: a "chat <model>" span with the token usage Claude returns. Never the prompt or the answer.
        using var llmCall = Telemetry.StartLlmCall(ProviderName, _options.Model);
        BetaMessage response;

        try
        {
            response = await _client.Beta.Messages.Create(parameters, cancellationToken);
        }
        catch (Exception ex)
        {
            llmCall.Failed(ex);
            throw;
        }

        llmCall.Activity?.SetTag("gen_ai.response.model", $"{response.Model}");
        llmCall.Activity?.SetTag("gen_ai.response.finish_reasons", $"{response.StopReason}");
        llmCall.Succeeded(
            response.Usage.InputTokens,
            response.Usage.OutputTokens,
            response.StopReason == "refusal" ? "refused" : "ok");

        if (response.StopReason == "refusal")
        {
            _logger.LogWarning(
                "Claude declined the request (category: {Category}).",
                response.StopDetails?.Category);

            return string.Empty;
        }

        if (response.StopReason == "max_tokens")
        {
            _logger.LogWarning(
                "Claude response hit max_tokens ({MaxTokens}); output may be truncated.",
                maxTokens);
        }

        var text = new StringBuilder();

        foreach (var block in response.Content)
        {
            if (block.TryPickText(out var textBlock))
                text.Append(textBlock.Text);
        }

        _logger.LogDebug(
            "Claude {Model} usage: input={Input} output={Output}",
            response.Model,
            response.Usage.InputTokens,
            response.Usage.OutputTokens);

        return text.ToString().Trim();
    }

    private static Effort ParseEffort(string? effort) =>
        effort?.Trim().ToLowerInvariant() switch
        {
            "medium" => Effort.Medium,
            "high" => Effort.High,
            "xhigh" => Effort.Xhigh,
            "max" => Effort.Max,
            _ => Effort.Low
        };
}
