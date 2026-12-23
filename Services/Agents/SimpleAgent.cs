using System.Text.Json;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// 7.1 Agent fundamentals: the smallest possible agent. No loop.
///   1. PERCEIVE the question
///   2. DECIDE on one tool (the LLM chooses)
///   3. ACT (our C# code runs the tool)
///   4. ANSWER from the tool's result
/// </summary>
public class SimpleAgent
{
    private readonly AgentLlm _llm;
    private readonly AgentToolbox _tools;
    private readonly AgentWriter _writer;
    private readonly AgentRun _run;

    public SimpleAgent(AgentLlm llm, AgentToolbox tools, AgentWriter writer, AgentRun run)
    {
        _llm = llm;
        _tools = tools;
        _writer = writer;
        _run = run;
    }

    /// <summary>The JSON the LLM must reply with: {"tool": "...", "arguments": {...}}</summary>
    private class Decision
    {
        public string Tool { get; set; } = "";
        public JsonElement Arguments { get; set; }
    }

    public async Task<AgentResult> RunAsync(string question, CancellationToken ct)
    {
        using var span = _run.StartSpan("SimpleAgent");

        _run.Question = question;

        // 1. PERCEIVE
        _run.Step("perceive", question);

        // 2. DECIDE: show the LLM the menu of tools and ask it to pick one.
        //    ($$$ means: {{{x}}} inserts x, and single { } stay as JSON braces.)
        var systemPrompt = $$$"""
            You choose the ONE best tool for a question. Tools:
            {{{_tools.Describe()}}}
            Company rules, policies and benefits always need search_documents.
            Reply with JSON only: {"tool": "<tool name>", "arguments": {"<parameter>": "<value>"}}
            """;

        var decision = await _llm.JsonAsync<Decision>(systemPrompt, $"Question: {question}", ct);

        // No usable answer from the model: searching is the safe default.
        var tool = AgentTools.Search;
        var rawArguments = default(JsonElement);

        if (decision != null && !string.IsNullOrWhiteSpace(decision.Tool))
        {
            tool = decision.Tool;
            rawArguments = decision.Arguments;
        }

        _run.Step("decide", $"Use {tool}");

        // 3. ACT: our code runs the tool the LLM chose.
        var arguments = _tools.ReadArguments(tool, rawArguments);
        var observation = await _tools.InvokeAsync(tool, arguments, ct);

        // 4. ANSWER from what the tool returned (nothing, if the tool failed).
        var facts = observation;

        if (AgentToolbox.IsFailure(observation))
        {
            facts = "";
        }

        var answer = await _writer.WriteAsync(question, facts, ct);
        return _run.Finish("7.1 Simple agent", answer);
    }
}
