using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// A tool handed to Agent Framework that writes every call in the diary (steps),
/// and keeps its result as evidence, so the number guard can check the final answer.
/// </summary>
public class TracedFunction : DelegatingAIFunction
{
    private readonly AgentRun _run;

    public TracedFunction(AIFunction inner, AgentRun run)
        : base(inner)
    {
        _run = run;
    }

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var value = await base.InvokeCoreAsync(arguments, cancellationToken);
        var result = value?.ToString() ?? "";

        var argumentTexts = new List<string>();

        foreach (var argument in arguments)
        {
            if (argument.Value != null)
            {
                argumentTexts.Add($"{argument.Key}: {argument.Value}");
            }
        }

        _run.Step("tool", $"{Name}({string.Join(", ", argumentTexts)})", result);

        if (!result.StartsWith("Error:", StringComparison.Ordinal))
        {
            _run.AddEvidence(result);
        }

        return result;
    }
}

/// <summary>
/// 7.10 A real agent doing real work: counts, finds and organises files on this computer.
/// Built with Microsoft Agent Framework (7.9): the framework runs the tool loop,
/// our C# tools (FileTools) hold all the safety rules.
/// </summary>
public class FileAgent
{
    public const string Topic = "7.10 File assistant";

    private readonly AgentChatClient _chat;
    private readonly FileTools _tools;
    private readonly AgentRun _run;

    public FileAgent(AgentChatClient chat, FileTools tools, AgentRun run)
    {
        _chat = chat;
        _tools = tools;
        _run = run;
    }

    public async Task<AgentResult> RunAsync(string question, CancellationToken ct)
    {
        using var span = _run.StartSpan("FileAgent");

        _run.Question = question;

        var instructions = $"""
            You help the user with files on their computer, using ONLY your tools.
            The folders you may use: {string.Join(", ", _tools.RootNames)}.
            - Never guess a number, a file name or a path: call a tool and repeat exactly what it returns.
            - "How many…" → count_files. "Where is…" / "find…" → find_files. "What is in…" → folder_summary.
            - To move files call propose_move. It does NOT move anything: tell the user a person must approve it
              on the Approvals page.
            - You cannot delete files. Say so if asked.
            Answer in at most 4 short sentences, and give full paths exactly as the tools return them.
            """;

        var tools = new List<AITool>();

        foreach (var function in _tools.Functions)
        {
            tools.Add(new TracedFunction(function, _run));
        }

        AIAgent agent = new ChatClientAgent(_chat, instructions, "FileAgent", tools: tools);
        var session = await agent.CreateSessionAsync(ct);

        string answer;

        try
        {
            // The framework's loop: ask the LLM → run the tool it picks → ask again → … → answer.
            var response = await agent.RunAsync(question, session, cancellationToken: ct);
            answer = response.Text;
            _run.Step("agent", "FileAgent answered", answer);
        }
        catch (AgentBudgetExceededException ex)
        {
            _run.Step("stop", ex.Message);
            return _run.Finish(Topic, PromptTemplates.NotFoundAnswer);
        }

        // The same guard as everywhere: every number in the answer must come from a tool.
        answer = _run.Guard(answer);

        return _run.Finish(Topic, answer);
    }
}
