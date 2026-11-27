using System.Diagnostics;
using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services;

/// <summary>
/// Loads the Ollama chat and embedding models in the background at startup, so the
/// first user question does not pay the 30-60 s model load. Failures are logged only:
/// the API starts normally even when Ollama is down.
/// </summary>
public class OllamaWarmupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly LlmOptions _options;
    private readonly ILogger<OllamaWarmupService> _logger;

    public OllamaWarmupService(
        IServiceScopeFactory scopeFactory,
        IOptions<LlmOptions> options,
        ILogger<OllamaWarmupService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Ollama.WarmUpOnStartup)
            return;

        // Let the web server finish starting first.
        await Task.Yield();

        using var scope = _scopeFactory.CreateScope();
        var timer = Stopwatch.StartNew();

        try
        {
            await scope.ServiceProvider
                .GetRequiredService<IEmbeddingService>()
                .GenerateEmbeddingsAsync(["warm-up"]);

            _logger.LogInformation("Embedding model warmed up in {Ms} ms.", timer.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Embedding model warm-up failed: {Message}", ex.Message);
        }

        // Only warm the chat model if Ollama actually serves generation or judging.
        if (_options.Provider != LlmProviders.Ollama && _options.JudgeProvider != LlmProviders.Ollama)
            return;

        timer.Restart();

        try
        {
            await scope.ServiceProvider
                .GetRequiredService<OllamaChatService>()
                .GenerateCompletionAsync("Reply with OK.", CompletionOptions.Text(maxTokens: 1), stoppingToken);

            _logger.LogInformation(
                "Chat model {Model} warmed up in {Ms} ms.",
                _options.Ollama.ChatModel,
                timer.ElapsedMilliseconds);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogWarning("Chat model warm-up failed: {Message}", ex.Message);
        }
    }
}
