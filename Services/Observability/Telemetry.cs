using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace DocumentRAG.Services.Observability;

/// <summary>
/// Stage 9: observability. The ONE place that names this app's spans and metrics.
///
/// .NET has tracing built in: an <see cref="ActivitySource"/> creates <see cref="Activity"/> objects
/// (OpenTelemetry calls them "spans"), and a <see cref="Meter"/> creates counters and histograms.
/// OpenTelemetry only LISTENS to these sources and exports what they record. Without a listener,
/// StartActivity returns null and costs almost nothing, so code always writes "activity?.SetTag(...)".
///
/// Security rule for everything here: record names, ids, counts, sizes, durations and status.
/// NEVER prompts, answers, document text, tool arguments or results, tokens, keys or passwords.
/// </summary>
public static class Telemetry
{
    public const string SourceName = "DocumentRAG";

    /// <summary>Microsoft.Extensions.AI's built-in gen_ai spans and metrics for the agents' chat client.</summary>
    public const string GenAiSourceName = "DocumentRAG.GenAI";

    public static readonly ActivitySource Source = new ActivitySource(SourceName, "1.0.0");
    public static readonly Meter Meter = new Meter(SourceName, "1.0.0");

    // ---------------- Metrics ----------------

    public static readonly Counter<long> AgentRuns =
        Meter.CreateCounter<long>("agent.runs", "{run}", "Agent runs, by agent and outcome.");

    public static readonly Histogram<double> AgentRunDuration =
        Meter.CreateHistogram<double>("agent.run.duration", "ms", "How long one agent run took.");

    public static readonly Histogram<long> AgentLlmCalls =
        Meter.CreateHistogram<long>("agent.llm_calls", "{call}", "LLM calls used by one agent run.");

    public static readonly Counter<long> LlmRequests =
        Meter.CreateCounter<long>("llm.requests", "{request}", "LLM requests, by provider, model and outcome.");

    public static readonly Histogram<double> LlmDuration =
        Meter.CreateHistogram<double>("llm.request.duration", "ms", "How long one LLM request took.");

    public static readonly Counter<long> LlmTokens =
        Meter.CreateCounter<long>("llm.tokens", "{token}", "Tokens used, by provider, model and type (input/output).");

    public static readonly Counter<long> ToolCalls =
        Meter.CreateCounter<long>("tool.calls", "{call}", "Tool calls, by tool, source and outcome.");

    public static readonly Histogram<double> ToolDuration =
        Meter.CreateHistogram<double>("tool.duration", "ms", "How long one tool call took.");

    public static readonly Counter<long> ApprovalEvents =
        Meter.CreateCounter<long>("approval.events", "{event}", "Approval workflow steps, by operation and resulting status.");

    public static readonly Counter<long> Retries =
        Meter.CreateCounter<long>("operation.retries", "{retry}", "Retries, by operation.");

    // ---------------- Attribute names ----------------
    // gen_ai.* follow the OpenTelemetry semantic conventions for generative AI, so tools that
    // understand those conventions (Aspire Dashboard, Jaeger, Grafana...) show them properly.

    public static class Tags
    {
        public const string AgentName = "agent.name";
        public const string AgentOutcome = "agent.outcome";
        public const string AgentSteps = "agent.steps";
        public const string AgentLlmCalls = "agent.llm_calls";

        public const string GenAiProvider = "gen_ai.provider.name";
        public const string GenAiOperation = "gen_ai.operation.name";
        public const string GenAiRequestModel = "gen_ai.request.model";
        public const string GenAiInputTokens = "gen_ai.usage.input_tokens";
        public const string GenAiOutputTokens = "gen_ai.usage.output_tokens";
        public const string LlmOutcome = "llm.outcome";
        public const string TokenType = "gen_ai.token.type";

        public const string ToolName = "tool.name";
        public const string ToolSource = "tool.source";
        public const string ToolOutcome = "tool.outcome";
        public const string ToolResultLength = "tool.result_length";
        public const string McpServer = "mcp.server";

        public const string ApprovalOperation = "approval.operation";
        public const string ApprovalStatus = "approval.status";
        public const string ApprovalId = "approval.id";
        public const string ApprovalDecision = "approval.decision";
        public const string ApprovalRetry = "approval.retry";

        public const string Operation = "operation";
        public const string ErrorType = "error.type";
    }

    // ---------------- Helpers ----------------

    /// <summary>Marks a span as failed with only the exception TYPE (messages can contain data).</summary>
    public static void RecordError(Activity? activity, Exception exception)
    {
        if (activity == null)
        {
            return;
        }

        activity.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
        activity.SetTag(Tags.ErrorType, exception.GetType().FullName);

        // The standard "exception" event, without the message and stack trace.
        activity.AddEvent(new ActivityEvent("exception", tags: new ActivityTagsCollection
        {
            ["exception.type"] = exception.GetType().FullName
        }));
    }

    /// <summary>Milliseconds since a <see cref="Stopwatch.GetTimestamp"/> value.</summary>
    public static double ElapsedMs(long startTimestamp)
    {
        return Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
    }

    /// <summary>One LLM request: a "chat {model}" span plus the llm.* metrics. Dispose it when the call ends.</summary>
    public static LlmCallScope StartLlmCall(string provider, string model, string operation = "chat")
    {
        return new LlmCallScope(provider, model, operation);
    }

    /// <summary>
    /// The llm.* metrics only, for a call whose SPAN someone else already makes
    /// (the agents' chat client: Microsoft.Extensions.AI's OpenTelemetryChatClient makes the gen_ai span).
    /// </summary>
    public static void RecordLlmMetrics(string provider, string model, string outcome, double elapsedMs, long? inputTokens, long? outputTokens)
    {
        var tags = new TagList
        {
            { Tags.GenAiProvider, provider },
            { Tags.GenAiRequestModel, model },
            { Tags.LlmOutcome, outcome }
        };

        LlmRequests.Add(1, tags);
        LlmDuration.Record(elapsedMs, tags);

        if (inputTokens is > 0)
        {
            LlmTokens.Add(inputTokens.Value, new TagList { { Tags.GenAiProvider, provider }, { Tags.GenAiRequestModel, model }, { Tags.TokenType, "input" } });
        }

        if (outputTokens is > 0)
        {
            LlmTokens.Add(outputTokens.Value, new TagList { { Tags.GenAiProvider, provider }, { Tags.GenAiRequestModel, model }, { Tags.TokenType, "output" } });
        }
    }

    /// <summary>One tool call: a "tool {name}" span plus the tool.* metrics.</summary>
    public static ToolCallScope StartToolCall(string tool, string source, string? mcpServer = null)
    {
        return new ToolCallScope(tool, source, mcpServer);
    }

    /// <summary>One approval workflow step ("propose", "confirm", "cancel", "decide").</summary>
    public static Activity? StartApproval(string operation, string? approvalId = null)
    {
        var activity = Source.StartActivity($"approval.{operation}");
        activity?.SetTag(Tags.ApprovalOperation, operation);

        if (approvalId != null)
        {
            activity?.SetTag(Tags.ApprovalId, approvalId);
        }

        return activity;
    }

    /// <summary>Ends an approval step: tags the status and counts it.</summary>
    public static void EndApproval(Activity? activity, string operation, string status, bool failed = false)
    {
        activity?.SetTag(Tags.ApprovalStatus, status);

        if (failed)
        {
            activity?.SetStatus(ActivityStatusCode.Error, status);
        }

        ApprovalEvents.Add(1,
            new KeyValuePair<string, object?>(Tags.ApprovalOperation, operation),
            new KeyValuePair<string, object?>(Tags.ApprovalStatus, status));
    }
}

/// <summary>See <see cref="Telemetry.StartLlmCall"/>. Call <see cref="Succeeded"/> with the token counts the provider returned.</summary>
public sealed class LlmCallScope : IDisposable
{
    private readonly string _provider;
    private readonly string _model;
    private readonly long _start = Stopwatch.GetTimestamp();
    private string _outcome = "error";

    internal LlmCallScope(string provider, string model, string operation)
    {
        _provider = provider;
        _model = model;

        // Span name per the gen_ai conventions: "{operation} {model}", e.g. "chat llama3.2:3b".
        Activity = Telemetry.Source.StartActivity($"{operation} {model}", ActivityKind.Client);
        Activity?.SetTag(Telemetry.Tags.GenAiProvider, provider);
        Activity?.SetTag(Telemetry.Tags.GenAiOperation, operation);
        Activity?.SetTag(Telemetry.Tags.GenAiRequestModel, model);
    }

    public Activity? Activity { get; }

    /// <summary>Token counts are optional: not every provider (or response) reports them.</summary>
    public void Succeeded(long? inputTokens, long? outputTokens, string outcome = "ok")
    {
        _outcome = outcome;

        if (inputTokens is > 0)
        {
            Activity?.SetTag(Telemetry.Tags.GenAiInputTokens, inputTokens.Value);
            Telemetry.LlmTokens.Add(inputTokens.Value, Tags("input"));
        }

        if (outputTokens is > 0)
        {
            Activity?.SetTag(Telemetry.Tags.GenAiOutputTokens, outputTokens.Value);
            Telemetry.LlmTokens.Add(outputTokens.Value, Tags("output"));
        }
    }

    public void Failed(Exception exception)
    {
        _outcome = "error";
        Telemetry.RecordError(Activity, exception);
    }

    public void Dispose()
    {
        Activity?.SetTag(Telemetry.Tags.LlmOutcome, _outcome);

        if (_outcome == "error" && Activity?.Status != ActivityStatusCode.Error)
        {
            Activity?.SetStatus(ActivityStatusCode.Error, "The LLM call did not complete.");
        }

        var tags = new TagList
        {
            { Telemetry.Tags.GenAiProvider, _provider },
            { Telemetry.Tags.GenAiRequestModel, _model },
            { Telemetry.Tags.LlmOutcome, _outcome }
        };

        Telemetry.LlmRequests.Add(1, tags);
        Telemetry.LlmDuration.Record(Telemetry.ElapsedMs(_start), tags);
        Activity?.Dispose();
    }

    private TagList Tags(string tokenType)
    {
        return new TagList
        {
            { Telemetry.Tags.GenAiProvider, _provider },
            { Telemetry.Tags.GenAiRequestModel, _model },
            { Telemetry.Tags.TokenType, tokenType }
        };
    }
}

/// <summary>
/// See <see cref="Telemetry.StartToolCall"/>. Call <see cref="Completed"/> with the tool's text result:
/// only its LENGTH and whether it failed are recorded, never the text.
/// Disposed without <see cref="Completed"/> = the call threw: outcome "error".
/// </summary>
public sealed class ToolCallScope : IDisposable
{
    private readonly string _tool;
    private readonly string _source;
    private readonly long _start = Stopwatch.GetTimestamp();
    private string _outcome = "error";

    internal ToolCallScope(string tool, string source, string? mcpServer)
    {
        _tool = tool;
        _source = source;

        Activity = Telemetry.Source.StartActivity($"tool {tool}");
        Activity?.SetTag(Telemetry.Tags.ToolName, tool);
        Activity?.SetTag(Telemetry.Tags.ToolSource, source);

        if (mcpServer != null)
        {
            Activity?.SetTag(Telemetry.Tags.McpServer, mcpServer);
        }
    }

    public Activity? Activity { get; }

    /// <summary>"Error: ..." = error, the "nothing found" text = empty, anything else = ok.</summary>
    public void Completed(string? result, bool isEmpty = false)
    {
        result ??= "";

        if (result.StartsWith("Error", StringComparison.Ordinal))
        {
            _outcome = "error";

            // The model sees the error text; the span only says that it failed.
            Activity?.SetStatus(ActivityStatusCode.Error, "The tool returned an error.");
        }
        else
        {
            _outcome = isEmpty ? "empty" : "ok";
        }

        Activity?.SetTag(Telemetry.Tags.ToolResultLength, result.Length);
    }

    public void Dispose()
    {
        Activity?.SetTag(Telemetry.Tags.ToolOutcome, _outcome);

        if (_outcome == "error" && Activity?.Status != ActivityStatusCode.Error)
        {
            Activity?.SetStatus(ActivityStatusCode.Error, "The tool call did not complete.");
        }

        var tags = new TagList
        {
            { Telemetry.Tags.ToolName, _tool },
            { Telemetry.Tags.ToolSource, _source },
            { Telemetry.Tags.ToolOutcome, _outcome }
        };

        Telemetry.ToolCalls.Add(1, tags);
        Telemetry.ToolDuration.Record(Telemetry.ElapsedMs(_start), tags);
        Activity?.Dispose();
    }
}

/// <summary>
/// One agent run: the parent span of every LLM and tool call the agent makes.
/// Created by <c>AgentRun.StartSpan</c>; the outcome is set by <c>AgentRun.Finish</c>.
/// Disposed without an outcome = the run threw or was cancelled: outcome "error".
/// </summary>
public sealed class AgentSpan : IDisposable
{
    private readonly string _agent;
    private readonly Func<int> _llmCalls;
    private readonly Func<int> _steps;
    private readonly Action<AgentSpan> _onDispose;
    private readonly long _start = Stopwatch.GetTimestamp();

    internal AgentSpan(string agent, Func<int> llmCalls, Func<int> steps, Action<AgentSpan> onDispose)
    {
        _agent = agent;
        _llmCalls = llmCalls;
        _steps = steps;
        _onDispose = onDispose;

        Activity = Telemetry.Source.StartActivity($"agent.run {agent}");
        Activity?.SetTag(Telemetry.Tags.AgentName, agent);
    }

    public Activity? Activity { get; }

    public string? Outcome { get; set; }

    public void Dispose()
    {
        var outcome = Outcome ?? "error";

        Activity?.SetTag(Telemetry.Tags.AgentOutcome, outcome);
        Activity?.SetTag(Telemetry.Tags.AgentLlmCalls, _llmCalls());
        Activity?.SetTag(Telemetry.Tags.AgentSteps, _steps());

        if (outcome == "error")
        {
            Activity?.SetStatus(ActivityStatusCode.Error, "The agent ended without an answer.");
        }

        var tags = new TagList
        {
            { Telemetry.Tags.AgentName, _agent },
            { Telemetry.Tags.AgentOutcome, outcome }
        };

        Telemetry.AgentRuns.Add(1, tags);
        Telemetry.AgentRunDuration.Record(Telemetry.ElapsedMs(_start), tags);
        Telemetry.AgentLlmCalls.Record(_llmCalls(), new TagList { { Telemetry.Tags.AgentName, _agent } });

        Activity?.Dispose();
        _onDispose(this);
    }
}
