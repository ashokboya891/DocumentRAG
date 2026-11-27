namespace DocumentRAG.Models;

/// <summary>Per-call generation settings shared by every chat provider.</summary>
public record CompletionOptions
{
    /// <summary>Ask the model for a JSON object only.</summary>
    public bool JsonOutput { get; init; }

    public int MaxTokens { get; init; } = 512;

    /// <summary>Ollama only; Claude's current models do not accept sampling parameters.</summary>
    public double Temperature { get; init; } = 0;

    public string? SystemPrompt { get; init; }

    public static CompletionOptions Json(int maxTokens = 512) =>
        new() { JsonOutput = true, MaxTokens = maxTokens };

    public static CompletionOptions Text(int maxTokens = 512) =>
        new() { JsonOutput = false, MaxTokens = maxTokens };
}
