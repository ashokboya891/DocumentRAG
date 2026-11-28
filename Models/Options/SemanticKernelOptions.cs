namespace DocumentRAG.Models.Options;

/// <summary>Semantic Kernel settings, bound from the "SemanticKernel" configuration section.</summary>
public class SemanticKernelOptions
{
    public const string SectionName = "SemanticKernel";

    /// <summary>
    /// OpenAI-compatible endpoint. Ollama serves one at /v1, so SK's stable OpenAI
    /// connector works with local models (including tool calling).
    /// </summary>
    public string Endpoint { get; set; } = "http://localhost:11434/v1";

    /// <summary>Chat model; empty = Llm:Ollama:ChatModel.</summary>
    public string? ModelId { get; set; }

    /// <summary>Ollama ignores the key, but the OpenAI client requires one.</summary>
    public string ApiKey { get; set; } = "ollama";

    /// <summary>Safety limit on model→tool round trips per question.</summary>
    public int MaxToolRounds { get; set; } = 4;

    /// <summary>Folder (under the content root) holding prompt-function plugins.</summary>
    public string PromptsDirectory { get; set; } = "Prompts";
}
