using System.Diagnostics;
using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;
using DocumentRAG.Services.SemanticKernel;
using DocumentRAG.Services.Observability;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.Agents;

/// <summary>One line of the agent's diary.</summary>
public record AgentStep(int Number, string Kind, string Detail, string? Result, double AtMs);

/// <summary>What every agent endpoint returns.</summary>
public record AgentResult(
    string Topic,
    string Answer,
    IReadOnlyList<AgentStep> Steps,
    IReadOnlyList<SkSource> Sources,
    int LlmCalls,
    double ElapsedMs,
    object? Extra = null);

/// <summary>Thrown when an agent has used all the LLM calls it is allowed in one request.</summary>
public class AgentBudgetExceededException : Exception
{
    public AgentBudgetExceededException(int limit)
        : base($"The agent stopped: it used its budget of {limit} LLM calls.")
    {
    }
}

/// <summary>
/// The agent's diary and budget for ONE request (registered as scoped).
/// The agent, its tools and the LLM wrapper all share the same instance.
/// </summary>
public class AgentRun
{
    private readonly AgentOptions _options;
    private readonly AgentTrace _trace;

    private readonly object _lock = new object();
    private readonly Stopwatch _timer = Stopwatch.StartNew();
    private readonly List<AgentStep> _steps = new List<AgentStep>();
    private readonly List<string> _evidence = new List<string>();
    private readonly Stack<AgentSpan> _spans = new Stack<AgentSpan>();
    private int _llmCalls;
    private bool _budgetExceeded;

    public AgentRun(IOptions<AgentOptions> options, AgentTrace trace)
    {
        _options = options.Value;
        _trace = trace;
    }

    /// <summary>The user's own words, when the whole run is about one question.</summary>
    public string Question { get; set; } = "";

    /// <summary>Earlier conversation: numbers in it are known, not invented.</summary>
    public string Known { get; set; } = "";

    /// <summary>False for Agentic RAG, which grades and rewrites by itself.</summary>
    public bool SearchChecksResults { get; set; } = true;

    public int LlmCalls
    {
        get { return Volatile.Read(ref _llmCalls); }
    }

    /// <summary>A copy of the diary so far.</summary>
    public IReadOnlyList<AgentStep> Steps
    {
        get
        {
            lock (_lock)
            {
                return new List<AgentStep>(_steps);
            }
        }
    }

    /// <summary>Everything the tools returned: the only facts an answer may rely on.</summary>
    public string Evidence
    {
        get
        {
            lock (_lock)
            {
                return string.Join("\n", _evidence);
            }
        }
    }

    /// <summary>
    /// Stage 9: starts the "agent.run" span. Use it at the top of an agent's RunAsync:
    ///   using var span = _run.StartSpan("ReAct");
    /// Every LLM call, tool call and HTTP call made while it is open becomes its child.
    /// Started inside the agent's own async method on purpose: Activity.Current flows DOWN into
    /// awaited calls, but a value set inside a constructor or a finished async call is lost.
    /// </summary>
    public AgentSpan StartSpan(string agentName)
    {
        var span = new AgentSpan(agentName, () => LlmCalls, StepCount, OnSpanEnded);

        lock (_lock)
        {
            _spans.Push(span);
        }

        return span;
    }

    private int StepCount()
    {
        lock (_lock)
        {
            return _steps.Count;
        }
    }

    /// <summary>A nested agent (e.g. one the router started) hands its outcome to the outer span.</summary>
    private void OnSpanEnded(AgentSpan span)
    {
        lock (_lock)
        {
            if (_spans.Count > 0 && ReferenceEquals(_spans.Peek(), span))
            {
                _spans.Pop();
            }

            if (_spans.Count > 0 && _spans.Peek().Outcome == null)
            {
                _spans.Peek().Outcome = span.Outcome;
            }
        }
    }

    /// <summary>Writes one line in the diary.</summary>
    public void Step(string kind, string detail, string? result = null)
    {
        lock (_lock)
        {
            var number = _steps.Count + 1;
            var atMs = Math.Round(_timer.Elapsed.TotalMilliseconds);

            _steps.Add(new AgentStep(number, kind, detail, Shorten(result), atMs));
        }
    }

    public void AddEvidence(string text)
    {
        lock (_lock)
        {
            _evidence.Add(text);
        }
    }

    /// <summary>Call before every LLM request. Throws when the budget is used up.</summary>
    public void SpendLlmCall()
    {
        var limit = Math.Max(1, _options.MaxLlmCalls);
        var callsSoFar = Interlocked.Increment(ref _llmCalls);

        if (callsSoFar > limit)
        {
            // Undo the count: this call is not made.
            Interlocked.Decrement(ref _llmCalls);

            // A span EVENT: a moment inside a span ("this happened at 12.3 s"), not a span of its own.
            _budgetExceeded = true;
            Activity.Current?.AddEvent(new ActivityEvent("agent.budget_exceeded", tags: new ActivityTagsCollection
            {
                ["agent.llm_call_limit"] = limit
            }));

            throw new AgentBudgetExceededException(limit);
        }
    }

    /// <summary>
    /// Last check before an answer leaves: a number that no tool returned
    /// (and that is not in the question) is treated as invented.
    /// </summary>
    public string Guard(string answer, params string[] alsoKnown)
    {
        var knownTexts = new List<string>();
        knownTexts.Add(Evidence);
        knownTexts.Add(Question);
        knownTexts.Add(Known);
        knownTexts.AddRange(alsoKnown);

        var invented = AgentGuard.UnsupportedNumbers(answer, knownTexts.ToArray());

        if (invented.Count == 0)
        {
            return answer;
        }

        Step("guard", $"Answer blocked: {string.Join(", ", invented)} not found in any tool result", answer);

        // Only HOW MANY numbers were blocked: the numbers themselves may be business data.
        Activity.Current?.AddEvent(new ActivityEvent("agent.guard_blocked", tags: new ActivityTagsCollection
        {
            ["agent.blocked_numbers"] = invented.Count
        }));

        return PromptTemplates.NotFoundAnswer;
    }

    /// <summary>Builds the response: cleaned answer, diary, sources, counts.</summary>
    public AgentResult Finish(string topic, string answer, object? extra = null)
    {
        if (answer == null)
        {
            answer = "";
        }

        answer = AgentGuard.CleanAnswer(answer, _trace.Sources.Count);

        if (answer.Length == 0)
        {
            answer = PromptTemplates.NotFoundAnswer;
        }

        // Sources listed next to "not found" would suggest the answer came from them.
        var sources = new List<SkSource>();

        if (answer != PromptTemplates.NotFoundAnswer)
        {
            var number = 1;

            foreach (var source in _trace.Sources)
            {
                sources.Add(new SkSource(number, source.FileName, source.ChunkIndex, source.ParentChunkIndex));
                number++;
            }
        }

        // Stage 9: the outcome of the open agent span (answered / not_found / budget_exceeded).
        lock (_lock)
        {
            if (_spans.Count > 0)
            {
                _spans.Peek().Outcome = _budgetExceeded
                    ? "budget_exceeded"
                    : answer == PromptTemplates.NotFoundAnswer ? "not_found" : "answered";
            }
        }

        var elapsedMs = Math.Round(_timer.Elapsed.TotalMilliseconds);
        return new AgentResult(topic, answer, Steps, sources, LlmCalls, elapsedMs, extra);
    }

    private static string? Shorten(string? text)
    {
        if (text != null && text.Length > 500)
        {
            return text.Substring(0, 500) + "...";
        }

        return text;
    }
}

/// <summary>
/// The LLM as the hand-written agents see it: ask for text or for JSON.
/// Every call is counted against the budget first.
/// </summary>
public class AgentLlm
{
    private readonly IChatCompletionService _chat;
    private readonly AgentRun _run;

    public AgentLlm(IChatCompletionService chat, AgentRun run)
    {
        _chat = chat;
        _run = run;
    }

    public async Task<string> TextAsync(string system, string prompt, CancellationToken ct, int maxTokens = 400)
    {
        _run.SpendLlmCall();

        var options = CompletionOptions.Text(maxTokens) with { SystemPrompt = system };
        return await _chat.GenerateCompletionAsync(prompt, options, ct);
    }

    /// <summary>Returns null when the model did not return usable JSON; every caller has a safe default.</summary>
    public async Task<T?> JsonAsync<T>(string system, string prompt, CancellationToken ct, int maxTokens = 400) where T : class
    {
        _run.SpendLlmCall();

        var options = CompletionOptions.Json(maxTokens) with { SystemPrompt = system };
        var raw = await _chat.GenerateCompletionAsync(prompt, options, ct);

        return JsonExtraction.TryDeserialize<T>(raw);
    }

    /// <summary>
    /// The JSON object as text, not converted to a class. For replies that need special reading,
    /// e.g. a small model that writes the same key twice ({"tasks": [...], "tasks": [...]}).
    /// </summary>
    public async Task<string?> JsonTextAsync(string system, string prompt, CancellationToken ct, int maxTokens = 400)
    {
        _run.SpendLlmCall();

        var options = CompletionOptions.Json(maxTokens) with { SystemPrompt = system };
        var raw = await _chat.GenerateCompletionAsync(prompt, options, ct);

        return JsonExtraction.ExtractObject(raw);
    }
}
