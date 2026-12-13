namespace DocumentRAG.Models.Options;

/// <summary>Hard limits for the Stage 7 agents. An agent loop without limits can run forever.</summary>
public class AgentOptions
{
    public const string SectionName = "Agents";

    /// <summary>Reason/act rounds for ReAct, tool calling and autonomous runs.</summary>
    public int MaxSteps { get; set; } = 5;

    /// <summary>LLM calls allowed in one request, across every step.</summary>
    public int MaxLlmCalls { get; set; } = 14;

    /// <summary>Wall-clock limit for an autonomous background run.</summary>
    public int MaxRunMinutes { get; set; } = 10;

    /// <summary>Agentic RAG: how many times a failed search may be reworded.</summary>
    public int MaxRewrites { get; set; } = 2;

    /// <summary>Recent messages kept word for word; older ones are summarized.</summary>
    public int ShortTermMessages { get; set; } = 6;

    /// <summary>Cosine similarity a long-term memory needs to be recalled.</summary>
    public double MemoryMinScore { get; set; } = 0.3;

    /// <summary>
    /// Cross-Encoder score (0-1) the grader's proof sentence needs to count as "about the question".
    /// Measured: wrong proofs score about 0.00002-0.001; right proofs 0.25-1.00.
    /// (0.3 was too strict: "my own car for work" vs "personal car ... INR 12 per kilometre" scores 0.25.)
    /// </summary>
    public double GraderMinScore { get; set; } = 0.05;

    public string MemoryFile { get; set; } = "App_Data/agent-memory.json";
}
