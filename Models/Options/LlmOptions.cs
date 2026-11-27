namespace DocumentRAG.Models.Options;

/// <summary>
/// LLM provider settings, bound from the "Llm" configuration section.
/// </summary>
public class LlmOptions
{
    public const string SectionName = "Llm";

    /// <summary>Provider used for answer generation, query rewriting and LLM reranking: Ollama | Claude.</summary>
    public string Provider { get; set; } = LlmProviders.Ollama;

    /// <summary>
    /// Provider used by the evaluation judges (faithfulness, answer relevance).
    /// A stronger judge than the generator gives more trustworthy metrics.
    /// </summary>
    public string JudgeProvider { get; set; } = LlmProviders.Ollama;

    public OllamaOptions Ollama { get; set; } = new();

    public ClaudeOptions Claude { get; set; } = new();
}

public class OllamaOptions
{
    public string BaseUrl { get; set; } = "http://localhost:11434/";

    public string ChatModel { get; set; } = "gemma3:4b";

    public string EmbeddingModel { get; set; } = "all-minilm:latest";

    public int TimeoutSeconds { get; set; } = 300;

    /// <summary>
    /// How long Ollama keeps models in memory after a request ("30m", "-1" = forever).
    /// Ollama's default (5m) unloads the model between questions, and reloading
    /// gemma3:4b costs 30-60 s on the next request.
    /// </summary>
    public string KeepAlive { get; set; } = "30m";

    /// <summary>Load the chat and embedding models at startup so the first user request is not a cold start.</summary>
    public bool WarmUpOnStartup { get; set; } = true;
}

public class ClaudeOptions
{
    /// <summary>Leave empty to use the ANTHROPIC_API_KEY environment variable.</summary>
    public string? ApiKey { get; set; }

    public string Model { get; set; } = "claude-opus-5-5";

    /// <summary>low | medium | high | xhigh | max</summary>
    public string Effort { get; set; } = "low";

    public int MaxTokens { get; set; } = 4096;

    public int TimeoutSeconds { get; set; } = 120;
}

public static class LlmProviders
{
    public const string Ollama = "Ollama";
    public const string Claude = "Claude";

    /// <summary>DI key for the judge (evaluation) chat service.</summary>
    public const string JudgeKey = "judge";
}
