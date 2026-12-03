using System.Collections.Concurrent;
using System.Text.Json;
using DocumentRAG.Services.SemanticKernel;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace DocumentRAG.Services.Agents;

/// <summary>Saved Agent Framework sessions (the conversation), as JSON. In memory, the newest 100.</summary>
public class AgentSessionStore
{
    private const int MaxKept = 100;

    private readonly ConcurrentDictionary<string, JsonElement> _sessions = new ConcurrentDictionary<string, JsonElement>();
    private readonly ConcurrentQueue<string> _order = new ConcurrentQueue<string>();

    public JsonElement? Get(string id)
    {
        if (_sessions.TryGetValue(id, out var state))
        {
            return state;
        }

        return null;
    }

    public void Save(string id, JsonElement state)
    {
        if (_sessions.TryAdd(id, state))
        {
            _order.Enqueue(id); // a new session
        }
        else
        {
            _sessions[id] = state; // an existing session: replace it
        }

        // Forget the oldest sessions, so memory does not grow forever.
        while (_order.Count > MaxKept)
        {
            if (_order.TryDequeue(out var oldest))
            {
                _sessions.TryRemove(oldest, out _);
            }
        }
    }
}

/// <summary>
/// 7.9 Microsoft Agent Framework, the successor of Semantic Kernel agents and AutoGen.
/// Everything built by hand in 7.1-7.8 (loop, tools, session, team) comes ready-made here.
/// </summary>
public class AgentFrameworkService
{
    private const string Instructions = $"""
        You are the company's policy assistant. For any question about company rules, amounts or policies
        call search_documents first. Answer only from tool results and keep citations like [1].
        Use calculate for arithmetic. If the tools do not give the answer, reply exactly:
        "{PromptTemplates.NotFoundAnswer}"
        At most 5 sentences.
        """;

    private readonly AgentChatClient _chat;
    private readonly AgentToolbox _tools;
    private readonly AgentRun _run;
    private readonly AgentSessionStore _sessions;

    public AgentFrameworkService(AgentChatClient chat, AgentToolbox tools, AgentRun run, AgentSessionStore sessions)
    {
        _chat = chat;
        _tools = tools;
        _run = run;
        _sessions = sessions;
    }

    /// <summary>One agent = LLM + instructions + tools. The framework runs the whole tool loop.</summary>
    public async Task<AgentResult> AskAsync(string question, string? sessionId, CancellationToken ct)
    {
        const string topic = "7.9 Agent Framework";

        // 1. The tools, wrapped so every call still goes through our toolbox checks.
        var agentTools = new List<AITool>();

        foreach (var function in _tools.Available(false))
        {
            agentTools.Add(new GuardedFunction(function, _tools, false));
        }

        // 2. The agent itself.
        AIAgent agent = new ChatClientAgent(_chat, Instructions, "PolicyAgent", tools: agentTools);

        // 3. The session = the agent's short-term memory. Saved as JSON, so it could go to a database.
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            sessionId = Guid.NewGuid().ToString("N");
        }

        var saved = _sessions.Get(sessionId);
        AgentSession session;

        if (saved != null)
        {
            session = await agent.DeserializeSessionAsync(saved.Value, cancellationToken: ct);
            _run.Known = saved.Value.GetRawText(); // numbers from earlier turns are known
        }
        else
        {
            session = await agent.CreateSessionAsync(ct);
        }

        _run.Question = question;

        // 4. Run. The framework asks the LLM, runs tools, and repeats until there is an answer.
        string answer;

        try
        {
            var response = await agent.RunAsync(question, session, cancellationToken: ct);
            answer = response.Text;
            _run.Step("agent", "PolicyAgent answered", answer);
        }
        catch (AgentBudgetExceededException ex)
        {
            _run.Step("stop", ex.Message);
            return _run.Finish(topic, PromptTemplates.NotFoundAnswer, new { sessionId });
        }

        // 5. The framework's loop trusts the model, so our number check is applied to its answer too.
        answer = _run.Guard(answer);

        // Every tool came back empty, yet the model said something: use the standard answer.
        if (_run.Evidence.Length == 0 && UsedAnyTool())
        {
            answer = PromptTemplates.NotFoundAnswer;
        }

        // 6. Save the session for the next question with the same sessionId.
        var state = await agent.SerializeSessionAsync(session, cancellationToken: ct);
        _sessions.Save(sessionId, state);

        return _run.Finish(topic, answer, new { sessionId });
    }

    /// <summary>A workflow: a Writer agent and an Editor agent in sequence, over passages found by our search.</summary>
    public async Task<AgentResult> WorkflowAsync(string question, CancellationToken ct)
    {
        const string topic = "7.9 Agent Framework workflow";

        // 1. Retrieval stays in code: a small model sometimes "forgets" to search.
        var facts = await _tools.SearchAsync(question, ct);

        if (AgentToolbox.IsFailure(facts))
        {
            return _run.Finish(topic, PromptTemplates.NotFoundAnswer);
        }

        // 2. Two agents, each with one job.
        var writer = new ChatClientAgent(
            _chat,
            "Answer the question using ONLY the passages in the message. Keep citations like [1]. At most 5 sentences.",
            "Writer");

        var editor = new ChatClientAgent(
            _chat,
            "You receive an answer. Return it as short, clear sentences for an employee. Keep every number and citation. " +
            "Add nothing. Return only the edited answer.",
            "Editor");

        // 3. The workflow: Writer's output is Editor's input.
        var agents = new List<AIAgent> { writer, editor };
        var workflow = AgentWorkflowBuilder.BuildSequential(true, agents);

        var input = new List<ChatMessage>();
        input.Add(new ChatMessage(ChatRole.User, $"Passages:\n{facts}\n\nQuestion: {question}"));

        await using var execution = await InProcessExecution.RunStreamingAsync(workflow, input, cancellationToken: ct);

        // The agents wait for this token before they take their turn.
        await execution.TrySendMessageAsync(new TurnToken(emitEvents: true));

        // 4. Watch the events while the agents work.
        var answer = "";
        var lastAgent = "";
        var spoken = new Dictionary<string, string>(); // agent -> what it wrote

        await foreach (var workflowEvent in execution.WatchStreamAsync(ct))
        {
            if (workflowEvent is AgentResponseUpdateEvent update)
            {
                // A piece of text from one agent.
                lastAgent = update.ExecutorId;

                if (!spoken.ContainsKey(lastAgent))
                {
                    spoken[lastAgent] = "";
                }

                spoken[lastAgent] = spoken[lastAgent] + update.Update.Text;
            }
            else if (workflowEvent is WorkflowOutputEvent output)
            {
                // The final output: take the last assistant message.
                if (output.Is<List<ChatMessage>>(out var messages) && messages != null)
                {
                    for (var i = messages.Count - 1; i >= 0; i--)
                    {
                        if (messages[i].Role == ChatRole.Assistant)
                        {
                            answer = messages[i].Text;
                            break;
                        }
                    }
                }
            }
            else if (workflowEvent is WorkflowErrorEvent error)
            {
                throw new InvalidOperationException("The workflow failed.", error.Exception);
            }
            else if (workflowEvent is ExecutorFailedEvent failed)
            {
                throw new InvalidOperationException($"Agent {failed.ExecutorId} failed.", failed.Data);
            }
        }

        foreach (var entry in spoken)
        {
            _run.Step("agent", entry.Key, entry.Value);
        }

        // No final output event: use what the last agent wrote.
        if (string.IsNullOrWhiteSpace(answer) && spoken.ContainsKey(lastAgent))
        {
            answer = spoken[lastAgent];
        }

        return _run.Finish(topic, _run.Guard(answer, question));
    }

    private bool UsedAnyTool()
    {
        foreach (var step in _run.Steps)
        {
            if (step.Kind == "tool")
            {
                return true;
            }
        }

        return false;
    }
}
