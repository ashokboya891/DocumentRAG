using DocumentRAG.Models.Options;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// 7.4 Tool calling: the model's BUILT-IN function calling (no JSON parsing by us), with our own loop.
/// Reading tools run at once. An ACTION (submit_request) only creates a proposal
/// that a person must approve.
/// </summary>
public class ToolCallingAgent
{
    private const string System = """
        You are a company assistant with tools. Company rules: search_documents. Arithmetic: calculate.
        Dates: get_date. Use submit_request ONLY when the user clearly asks you to submit, book or
        request something; never for a question. Call one tool at a time.
        """;

    // Checked in code, because the model sometimes "requests" things when it was only asked a question.
    private static readonly string[] ActionWords = { "submit", "book", "request", "apply", "raise", "file a", "create" };

    private readonly AgentChatClient _chat;
    private readonly AgentToolbox _tools;
    private readonly AgentWriter _writer;
    private readonly AgentRun _run;
    private readonly ApprovalStore _approvals;
    private readonly AgentOptions _options;

    public ToolCallingAgent(
        AgentChatClient chat,
        AgentToolbox tools,
        AgentWriter writer,
        AgentRun run,
        ApprovalStore approvals,
        IOptions<AgentOptions> options)
    {
        _chat = chat;
        _tools = tools;
        _writer = writer;
        _run = run;
        _approvals = approvals;
        _options = options.Value;
    }

    /// <summary>True for an order ("Submit a leave request"), false for a question ("How do I request leave?").</summary>
    public static bool MayAct(string question)
    {
        if (question.TrimEnd().EndsWith('?'))
        {
            return false;
        }

        foreach (var word in ActionWords)
        {
            if (question.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public async Task<AgentResult> RunAsync(string question, CancellationToken ct)
    {
        using var span = _run.StartSpan("ToolCallingAgent");

        _run.Question = question;
        var mayAct = MayAct(question);

        // Requests that were already waiting before this run started (not ours).
        var waitingBefore = new HashSet<string>();

        foreach (var pending in _approvals.Pending)
        {
            waitingBefore.Add(pending.Id);
        }

        var createdByThisRun = new List<PendingAction>();
        var searched = false;

        // Did the model use one of our own C# tools (get_date, calculate)? And what did it say at the end?
        var usedOwnTool = false;
        var modelAnswer = "";

        // The conversation sent to the model. It grows in every round.
        var messages = new List<ChatMessage>();
        messages.Add(new ChatMessage(ChatRole.System, System));
        messages.Add(new ChatMessage(ChatRole.User, question));

        // Declarations only: the model sees the tools, but only our loop below can run them.
        var chatOptions = new ChatOptions();
        chatOptions.Tools = new List<AITool>();

        foreach (var function in _tools.Available(mayAct))
        {
            chatOptions.Tools.Add(function.AsDeclarationOnly());
        }

        for (var round = 1; round <= _options.MaxSteps; round++)
        {
            // 1. Ask the model. It answers with text, or with a request to call tools.
            ChatResponse response;

            try
            {
                response = await _chat.GetResponseAsync(messages, chatOptions, ct);
            }
            catch (AgentBudgetExceededException ex)
            {
                _run.Step("stop", ex.Message);
                break;
            }

            messages.AddRange(response.Messages);

            // 2. Collect the tool calls it asked for.
            var calls = new List<FunctionCallContent>();

            foreach (var message in response.Messages)
            {
                foreach (var content in message.Contents)
                {
                    if (content is FunctionCallContent call)
                    {
                        calls.Add(call);
                    }
                }
            }

            // 3. It stopped without having found anything: look it up once ourselves.
            if (calls.Count == 0 && _run.Evidence.Length == 0 && !searched)
            {
                _run.Step("guard", "Stopped without any facts; searching for it");
                searched = true;

                var found = await _tools.SearchAsync(question, ct);

                if (AgentToolbox.IsFailure(found))
                {
                    break;
                }

                messages.Add(new ChatMessage(ChatRole.User, $"Search results:\n{found}\n\nUse calculate if the question needs arithmetic."));
                continue;
            }

            // 4. No more tool calls: the model is done.
            if (calls.Count == 0)
            {
                _run.Step("model", "Asked for no more tools", response.Text);
                modelAnswer = response.Text;
                break;
            }

            // 5. Run every tool it asked for, and give it the results.
            foreach (var call in calls)
            {
                _run.Step("model", $"Asked for {call.Name}");

                if (call.Name == AgentTools.Search)
                {
                    searched = true;
                }
                else
                {
                    usedOwnTool = true;
                }

                IDictionary<string, object?> arguments = new Dictionary<string, object?>();

                if (call.Arguments != null)
                {
                    arguments = call.Arguments;
                }

                var result = await _tools.InvokeAsync(call.Name, arguments, ct, mayAct);

                var toolResult = new FunctionResultContent(call.CallId, result);
                messages.Add(new ChatMessage(ChatRole.Tool, new List<AIContent> { toolResult }));

                // Did this call create a request that now waits for approval?
                foreach (var pending in _approvals.Pending)
                {
                    var isNew = !waitingBefore.Contains(pending.Id);
                    var isThisOne = result.StartsWith($"Request {pending.Id} ", StringComparison.Ordinal);

                    if (isNew && isThisOne)
                    {
                        createdByThisRun.Add(pending);
                        break;
                    }
                }
            }

            // A request was prepared: stop here and let a person decide.
            if (createdByThisRun.Count > 0)
            {
                break;
            }
        }

        // 6. The answer. When something waits for approval, CODE writes the message:
        //    the model must never be the one claiming that something was submitted.
        string answer;

        if (createdByThisRun.Count > 0)
        {
            var descriptions = new List<string>();

            foreach (var pending in createdByThisRun)
            {
                descriptions.Add($"{pending.Id} ({pending.Type}: {pending.Details})");
            }

            answer = $"I prepared {createdByThisRun.Count} request(s). Nothing is submitted until a person approves: " +
                     string.Join("; ", descriptions);
        }
        else if (usedOwnTool && !searched && !string.IsNullOrWhiteSpace(modelAnswer))
        {
            // Only our C# tools were used (date, calculate), no documents. The literal writer is made for
            // document answers: it said "not found" to "date pls" because no fact says "date pls".
            // So keep the model's own answer. The number guard still blocks any number no tool returned.
            _run.Step("answer", "Only our own tools were used (no documents): kept the model's answer");
            answer = _run.Guard(modelAnswer, question);
        }
        else
        {
            answer = await _writer.WriteAsync(question, _run.Evidence, ct);
        }

        return _run.Finish("7.4 Tool calling", answer, new { waitingForApproval = createdByThisRun });
    }
}
