using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace DocumentRAG.Services.Agents;

/// <summary>One agent the router can choose, with the lesson it comes from and when to use it.</summary>
public record RouteInfo(string Agent, string Lesson, string Name, string WhenToUse, string Example, bool InAuto);

/// <summary>One rule the router checked. The UI shows all of them, so you can see WHY an agent was chosen.</summary>
public record RouteCheck(string Rule, string Agent, bool Matched, string Explanation);

/// <summary>The router's decision: which agent, why, and the question that agent receives.</summary>
public record RouteDecision(
    string Agent,
    string Reason,
    string Question,
    string? Original,
    IReadOnlyList<RouteCheck> Checks);

/// <summary>What POST /agents/ask returns: the decision + the agent's answer (or a background run).</summary>
public record RoutedReply(RouteDecision Decision, AgentResult? Result, WorkflowRun? Run);

/// <summary>
/// The last question and answer of every chat, so a follow-up such as "How much is that for 150 km?"
/// can be rewritten into a full question. In memory, the newest 200 chats.
/// </summary>
public class ChatHistoryStore
{
    private const int MaxKept = 200;

    private readonly ConcurrentDictionary<string, ChatTurn> _turns = new ConcurrentDictionary<string, ChatTurn>();
    private readonly ConcurrentQueue<string> _order = new ConcurrentQueue<string>();

    public ChatTurn? Last(string sessionId)
    {
        if (_turns.TryGetValue(sessionId, out var turn))
        {
            return turn;
        }

        return null;
    }

    public void Save(string sessionId, string question, string answer)
    {
        var turn = new ChatTurn(question, answer);

        if (_turns.TryAdd(sessionId, turn))
        {
            _order.Enqueue(sessionId);
        }
        else
        {
            _turns[sessionId] = turn;
        }

        while (_order.Count > MaxKept)
        {
            if (_order.TryDequeue(out var oldest))
            {
                _turns.TryRemove(oldest, out _);
            }
        }
    }
}

public record ChatTurn(string Question, string Answer);

/// <summary>
/// The front door of the whole product: ONE endpoint for every question.
/// It decides which agent (lessons 7.1-7.9) should answer, explains why, and runs it.
///
/// How it decides, in order (the first rule that matches wins):
///   0. Follow-up?        "How much is that…" → rewrite into a full question first (1 LLM call)
///   1. About the user?   "Remember that I…"  → memory agent (7.5)
///   1b. About files?     "How many videos…"  → file assistant: count, find, move with approval (7.10)
///   2. Wants an action?  "Submit a request…" → tool calling + human approval (7.4)
///   3. A big goal?       "Prepare me for…"   → autonomous workflow in the background (7.6)
///   4. Several parts?    "…, and how…?"      → multi-agent team (7.8)
///   5. Only maths?       "What is 17 * 23?"  → simple agent with the calculator (7.1)
///   6. Needs maths on a policy number? "How much for 150 km" → Agent Framework: search + calculator (7.9)
///   7. Anything else     → agentic RAG (7.7), which itself decides "company or general?"
///
/// The rules are plain C#: free, instant, and easy to explain. Only the follow-up rewrite uses the LLM.
/// </summary>
public class ChatRouter
{
    public const string Auto = "auto";

    /// <summary>Every agent, for the UI's dropdown and its "how it decides" page.</summary>
    public static readonly IReadOnlyList<RouteInfo> Catalog = new List<RouteInfo>
    {
        new RouteInfo("memory", "7.5", "Memory agent",
            "The user talks about themself or asks you to remember something.",
            "Remember that I work in the Sales team.", true),
        new RouteInfo("files", "7.10", "File assistant",
            "Files on this computer: count them, find where one is, or move them (a person approves moves).",
            "How many images are in my Downloads folder?", true),
        new RouteInfo("tools", "7.4", "Tool calling + approval",
            "The user asks you to DO something (submit, book, apply). A human must approve it.",
            "Submit a leave request for 3 days next week", true),
        new RouteInfo("autonomous", "7.6", "Autonomous workflow",
            "A big goal with several steps. It runs in the background and you check on it.",
            "Prepare me for an international business trip", true),
        new RouteInfo("team", "7.8", "Multi-agent team",
            "One message holds two or more separate questions.",
            "What is the minimum password length, and how early must I request an international trip?", true),
        new RouteInfo("simple", "7.1", "Simple agent",
            "Plain arithmetic: no company rule is needed.",
            "What is 17 * 23?", true),
        new RouteInfo("framework", "7.9", "Agent Framework (search + calculator)",
            "Maths on a number that must first be looked up in a policy. Also keeps a session.",
            "How much is the mileage reimbursement for 150 km?", true),
        new RouteInfo("rag", "7.7", "Agentic RAG",
            "The default: one question about company policies. It checks its sources and admits when it can't find out.",
            "Is 2FA required?", true),
        new RouteInfo("react", "7.2", "ReAct agent",
            "Teaching version: think, act, observe in a loop. Not chosen automatically.",
            "What is the hotel limit for 3 nights in London?", false),
        new RouteInfo("plan", "7.3", "Planning agent",
            "Teaching version: writes a to-do list first. Not chosen automatically.",
            "Compare the leave and travel approval rules", false),
        new RouteInfo("workflow", "7.9", "Agent Framework workflow (Writer → Editor)",
            "Teaching version: two agents in a line. Not chosen automatically.",
            "What is the mileage rate if I drive my own car for work?", false)
    };

    private static readonly Regex AboutTheUser = new Regex(
        @"\b(remember|forget|my name|i am|i'm|i work|i prefer|i like|i live|about me|do you know me)\b",
        RegexOptions.IgnoreCase);

    // Files on this computer. Needs BOTH a file action and a file word ("how many … videos",
    // "move … photos"), so a policy question like "Can I post photos of the office?" is not caught.
    private static readonly Regex FileAction = new Regex(
        @"\b(how many|count|find|where is|where's|locate|move|list|show me|organi[sz]e|sort|what is in|what's in|delete|remove|rename|copy)\b",
        RegexOptions.IgnoreCase);

    private static readonly Regex FileWord = new Regex(
        @"\b(files?|folders?|photos|pictures|images|videos|downloads|desktop)\b",
        RegexOptions.IgnoreCase);

    // ...or a file name like "resume.pdf", or "find my …" / "where is my …".
    private static readonly Regex FileName = new Regex(
        @"\w\.(pdf|docx?|xlsx?|pptx?|jpe?g|png|gif|mp4|mov|zip|txt|csv)\b|\b(where is|locate|find) my\b",
        RegexOptions.IgnoreCase);

    private static readonly Regex BigGoal = new Regex(
        @"^\s*(please\s+)?(help me\s+)?(prepare|plan|organi[sz]e|get me ready|onboard)\b|\bchecklist\b",
        RegexOptions.IgnoreCase);

    // ", and how ...", " and what ...": a second question glued to the first one.
    private static readonly Regex SecondQuestion = new Regex(
        @"\band\s+(how|what|when|where|who|which|can|do|does|is|are|must|should|will)\b",
        RegexOptions.IgnoreCase);

    // Only numbers and + - * / x ( ) % . , e.g. "What is 17 * 23?"
    private static readonly Regex OnlyMaths = new Regex(
        @"^\s*(what is|what's|calculate|compute)?\s*[\d\s.,+\-*/x×()%]+\??\s*$",
        RegexOptions.IgnoreCase);

    private static readonly Regex NeedsMaths = new Regex(
        @"\b(how much|total|cost|calculate|for \d+)\b",
        RegexOptions.IgnoreCase);

    // Words that point back at the previous answer: "that", "it", "what about"...
    private static readonly Regex PointsBack = new Regex(
        @"\b(that|it|this|those|them|same|there)\b|^\s*(and|also|what about|how about)\b",
        RegexOptions.IgnoreCase);

    private readonly IServiceProvider _services;
    private readonly AgentLlm _llm;
    private readonly AgentRun _run;
    private readonly ChatHistoryStore _history;
    private readonly WorkflowStore _workflows;

    public ChatRouter(IServiceProvider services, AgentLlm llm, AgentRun run, ChatHistoryStore history, WorkflowStore workflows)
    {
        _services = services;
        _llm = llm;
        _run = run;
        _history = history;
        _workflows = workflows;
    }

    /// <summary>
    /// The rules alone, without any LLM: which agent would answer this question?
    /// Used by POST /agents/ask and by the UI's live preview while typing.
    /// </summary>
    public static RouteDecision Decide(string question, string? original = null)
    {
        var checks = new List<RouteCheck>();

        checks.Add(new RouteCheck("About the user?", "memory", AboutTheUser.IsMatch(question),
            "Words like \"remember\", \"I am\", \"my name\": the user talks about themself."));

        checks.Add(new RouteCheck("About files?", "files", IsAboutFiles(question),
            "A file action (how many, find, move…) with a file word (files, folder, videos, Downloads…), or a file name like resume.pdf."));

        checks.Add(new RouteCheck("Wants an action?", "tools", ToolCallingAgent.MayAct(question),
            "An action word (submit, book, apply, request…) and it is not a question (no \"?\" at the end)."));

        checks.Add(new RouteCheck("A big goal?", "autonomous", BigGoal.IsMatch(question),
            "Starts with \"prepare\", \"plan\", \"organise\"…, or asks for a checklist: many steps, so it runs in the background."));

        checks.Add(new RouteCheck("Several questions in one?", "team", IsMultiPart(question),
            "Two \"?\", or \"and how / and what / and when…\": each part gets its own specialist."));

        checks.Add(new RouteCheck("Only maths?", "simple", OnlyMaths.IsMatch(question),
            "Just numbers and + - * /: the calculator is enough, no documents needed."));

        checks.Add(new RouteCheck("Maths on a policy number?", "framework", NeedsMaths.IsMatch(question) && ContainsDigit(question),
            "\"how much / total / cost\" plus a number: look the rate up, then calculate."));

        checks.Add(new RouteCheck("Anything else", "rag", true,
            "The default: one question about company policies, answered with checked sources."));

        // The first rule that matches wins.
        foreach (var check in checks)
        {
            if (check.Matched)
            {
                return new RouteDecision(check.Agent, check.Rule + " " + check.Explanation, question, original, checks);
            }
        }

        // Not reached: the last rule always matches.
        return new RouteDecision("rag", "Default", question, original, checks);
    }

    /// <summary>A short message that points back at the previous answer, e.g. "How much is that for 150 km?".</summary>
    public static bool LooksLikeFollowUp(string message)
    {
        var words = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return words.Length <= 12 && PointsBack.IsMatch(message);
    }

    /// <summary>Decides, then runs the chosen agent.</summary>
    public async Task<RoutedReply> AskAsync(string message, string sessionId, string userId, string mode, CancellationToken ct)
    {
        RouteDecision decision;

        if (string.IsNullOrWhiteSpace(mode) || mode == Auto)
        {
            // 0. A follow-up is rewritten into a full question first, so every agent understands it.
            var question = message;
            string? original = null;
            var last = _history.Last(sessionId);

            if (last != null && LooksLikeFollowUp(message))
            {
                question = await MakeStandaloneAsync(last, message, ct);

                if (question != message)
                {
                    original = message;
                    _run.Step("router", "Follow-up: rewritten into a full question using the previous answer", question);
                }
            }

            decision = Decide(question, original);
        }
        else
        {
            var checks = new List<RouteCheck>();
            checks.Add(new RouteCheck("Chosen by hand", mode, true, "You picked this agent in the dropdown."));
            decision = new RouteDecision(mode, "Chosen by hand in the dropdown.", message, null, checks);
        }

        _run.Step("router", $"Chose the {decision.Agent} agent", decision.Reason);

        // The autonomous workflow runs in the background: return its ticket, the UI polls it.
        if (decision.Agent == "autonomous")
        {
            var run = _workflows.Start(decision.Question);

            if (run == null)
            {
                throw new InvalidOperationException("Too many background runs are waiting. Try again later.");
            }

            return new RoutedReply(decision, null, run);
        }

        var result = await RunAgentAsync(decision.Agent, decision.Question, sessionId, userId, ct);

        // Remember this turn for the next follow-up (a "not found" is no use to build on).
        if (result.Answer != PromptTemplates.NotFoundAnswer)
        {
            _history.Save(sessionId, decision.Question, result.Answer);
        }

        return new RoutedReply(decision, result, null);
    }

    private async Task<AgentResult> RunAgentAsync(string agent, string question, string sessionId, string userId, CancellationToken ct)
    {
        switch (agent)
        {
            case "memory":
                return await _services.GetRequiredService<MemoryAgent>().ChatAsync(userId, question, ct);
            case "files":
                return await _services.GetRequiredService<FileAgent>().RunAsync(question, ct);
            case "tools":
                return await _services.GetRequiredService<ToolCallingAgent>().RunAsync(question, ct);
            case "team":
                return await _services.GetRequiredService<MultiAgentTeam>().RunAsync(question, ct);
            case "simple":
                return await _services.GetRequiredService<SimpleAgent>().RunAsync(question, ct);
            case "framework":
                return await _services.GetRequiredService<AgentFrameworkService>().AskAsync(question, sessionId, ct);
            case "workflow":
                return await _services.GetRequiredService<AgentFrameworkService>().WorkflowAsync(question, ct);
            case "react":
                return await _services.GetRequiredService<ReActAgent>().RunAsync(question, ct);
            case "plan":
                return await _services.GetRequiredService<PlanningAgent>().RunAsync(question, ct);
            case "rag":
                return await _services.GetRequiredService<AgenticRagAgent>().RunAsync(question, ct);
            default:
                throw new ArgumentException($"Unknown agent '{agent}'.");
        }
    }

    /// <summary>The one LLM call of the router: "How much is that for 150 km?" → a question that stands alone.</summary>
    private async Task<string> MakeStandaloneAsync(ChatTurn last, string followUp, CancellationToken ct)
    {
        var rewritten = await _llm.TextAsync(
            """
            Rewrite the user's follow-up as ONE question that makes sense on its own, without the conversation.
            When the follow-up points back ("that", "it"), copy the facts it refers to (numbers, names) from the conversation.
            Reply with the question only.
            """,
            $"Conversation:\nUser: {last.Question}\nAssistant: {last.Answer}\n\nFollow-up: {followUp}\n\nQuestion:",
            ct,
            80);

        // Keep only the first line, without quotes. Nothing usable: keep the user's own words.
        var firstLine = rewritten.Trim().Split('\n')[0].Trim().Trim('"');

        if (firstLine.Length < 5)
        {
            return followUp;
        }

        return firstLine;
    }

    private static bool IsAboutFiles(string question)
    {
        if (FileName.IsMatch(question))
        {
            return true;
        }

        return FileAction.IsMatch(question) && FileWord.IsMatch(question);
    }

    private static bool IsMultiPart(string question)
    {
        var questionMarks = 0;

        foreach (var character in question)
        {
            if (character == '?')
            {
                questionMarks++;
            }
        }

        return questionMarks >= 2 || SecondQuestion.IsMatch(question);
    }

    private static bool ContainsDigit(string text)
    {
        foreach (var character in text)
        {
            if (char.IsDigit(character))
            {
                return true;
            }
        }

        return false;
    }
}
