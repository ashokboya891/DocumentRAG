using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Text;
using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services;
using DocumentRAG.Services.Agents;
using DocumentRAG.Services.FlowPilot;
using DocumentRAG.Services.Observability;
using DocumentRAG.Services.SemanticKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace DocumentRAG.Tests.Unit;

/// <summary>
/// Stage 9 observability. Spans are captured in memory with an ActivityListener (no exporter, no backend),
/// and each test only looks at spans of ITS OWN trace, so tests running in parallel do not mix.
/// </summary>
public class TelemetryTests
{
    private const string Secret = "CONFIDENTIAL-salary-of-Asha";
    private const string FakeJwt = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.c2lnbmF0dXJlLXZhbHVl";

    // ---------------- Helpers ----------------

    /// <summary>Starts a root span for the test and collects every DocumentRAG span of the same trace.</summary>
    private sealed class SpanCollector : IDisposable
    {
        private static readonly ActivitySource TestSource = new ActivitySource("DocumentRAG.Tests");
        private readonly ActivityListener _listener;
        private readonly ConcurrentQueue<Activity> _stopped = new ConcurrentQueue<Activity>();

        public SpanCollector()
        {
            _listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name is Telemetry.SourceName or "DocumentRAG.Tests",
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activity => _stopped.Enqueue(activity)
            };

            ActivitySource.AddActivityListener(_listener);
            Root = TestSource.StartActivity("test-root")!;
        }

        public Activity Root { get; }

        public List<Activity> Spans => _stopped.Where(a => a.TraceId == Root.TraceId && !ReferenceEquals(a, Root)).ToList();

        public Activity Single(string name) => Assert.Single(Spans, s => s.DisplayName == name);

        public void Dispose()
        {
            Root.Dispose();
            _listener.Dispose();
        }
    }

    private sealed class Tools(params AIFunction[] functions) : IAgentToolSource
    {
        public IReadOnlyList<AIFunction> Functions { get; } = functions;
    }

    private static AgentRun NewRun(int maxLlmCalls = 14)
    {
        return new AgentRun(Options.Create(new AgentOptions { MaxLlmCalls = maxLlmCalls }), new AgentTrace());
    }

    private static void AssertNothingSensitive(IEnumerable<Activity> spans)
    {
        foreach (var span in spans)
        {
            foreach (var tag in span.TagObjects)
            {
                var value = Convert.ToString(tag.Value) ?? "";
                Assert.DoesNotContain(Secret, value);
                Assert.DoesNotContain(FakeJwt, value);
            }

            foreach (var activityEvent in span.Events)
            {
                foreach (var tag in activityEvent.Tags)
                {
                    Assert.DoesNotContain(Secret, Convert.ToString(tag.Value) ?? "");
                }
            }
        }
    }

    // ---------------- Tool calls ----------------

    [Fact]
    public async Task ToolCall_CreatesSpan_WithOutcomeAndLength_ButNoArgumentsOrResult()
    {
        using var collector = new SpanCollector();
        var run = NewRun();
        var tools = new AgentToolbox(new Tools(
            AIFunctionFactory.Create((string query) => $"[1] passage about {Secret}", "search_documents")), run);

        var result = await tools.InvokeAsync("search_documents", new Dictionary<string, object?> { ["query"] = Secret }, CancellationToken.None);

        var span = collector.Single("tool search_documents");
        Assert.Equal("ok", span.GetTagItem(Telemetry.Tags.ToolOutcome));
        Assert.Equal("local", span.GetTagItem(Telemetry.Tags.ToolSource));
        Assert.Equal(result.Length, span.GetTagItem(Telemetry.Tags.ToolResultLength));
        Assert.Equal(ActivityStatusCode.Unset, span.Status);
        AssertNothingSensitive(collector.Spans);
    }

    [Fact]
    public async Task FailedToolCall_IsAnErrorSpan()
    {
        using var collector = new SpanCollector();
        var run = NewRun();
        var tools = new AgentToolbox(new Tools(
            AIFunctionFactory.Create(string (string query) => throw new InvalidOperationException(Secret), "search_documents")), run);

        var result = await tools.InvokeAsync("search_documents", new Dictionary<string, object?> { ["query"] = "x" }, CancellationToken.None);

        Assert.StartsWith("Error:", result);
        var span = collector.Single("tool search_documents");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal("error", span.GetTagItem(Telemetry.Tags.ToolOutcome));
        AssertNothingSensitive(collector.Spans); // the exception message stays out of the span
    }

    [Fact]
    public async Task UnknownTool_IsRecordedAsUnknown_NotAsTheInventedName()
    {
        using var collector = new SpanCollector();
        var tools = new AgentToolbox(new Tools(AIFunctionFactory.Create(() => "x", "get_date")), NewRun());

        await tools.InvokeAsync("delete_everything", new Dictionary<string, object?>(), CancellationToken.None);

        var span = collector.Single("tool unknown");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
    }

    // ---------------- Agent runs ----------------

    [Fact]
    public async Task AgentSpan_IsTheParentOfToolSpans_AndRecordsTheOutcome()
    {
        using var collector = new SpanCollector();
        var run = NewRun();
        var tools = new AgentToolbox(new Tools(AIFunctionFactory.Create((string expression) => "2", "calculate")), run);

        using (run.StartSpan("TestAgent"))
        {
            run.Question = "1+1";
            await tools.InvokeAsync("calculate", new Dictionary<string, object?> { ["expression"] = "1+1" }, CancellationToken.None);
            run.Finish("test", "It is 2.");
        }

        var agent = collector.Single("agent.run TestAgent");
        var tool = collector.Single("tool calculate");

        Assert.Equal(agent.SpanId, tool.ParentSpanId);
        Assert.Equal(collector.Root.SpanId, agent.ParentSpanId);
        Assert.Equal("answered", agent.GetTagItem(Telemetry.Tags.AgentOutcome));
        Assert.Equal(1, agent.GetTagItem(Telemetry.Tags.AgentSteps));
    }

    [Fact]
    public void AgentSpan_WithoutFinish_IsAnError()
    {
        using var collector = new SpanCollector();
        var run = NewRun();

        using (run.StartSpan("CrashingAgent"))
        {
            // an exception would leave here without Finish
        }

        var agent = collector.Single("agent.run CrashingAgent");
        Assert.Equal(ActivityStatusCode.Error, agent.Status);
        Assert.Equal("error", agent.GetTagItem(Telemetry.Tags.AgentOutcome));
    }

    [Fact]
    public void BudgetExceeded_IsAnEvent_AndTheOutcome()
    {
        using var collector = new SpanCollector();
        var run = NewRun(maxLlmCalls: 1);

        using (run.StartSpan("BusyAgent"))
        {
            run.SpendLlmCall();
            Assert.Throws<AgentBudgetExceededException>(() => run.SpendLlmCall());
            run.Finish("test", PromptTemplates.NotFoundAnswer);
        }

        var agent = collector.Single("agent.run BusyAgent");
        Assert.Contains(agent.Events, e => e.Name == "agent.budget_exceeded");
        Assert.Equal("budget_exceeded", agent.GetTagItem(Telemetry.Tags.AgentOutcome));
        Assert.Equal(1, agent.GetTagItem(Telemetry.Tags.AgentLlmCalls));
    }

    // ---------------- LLM calls ----------------

    private sealed class FakeOllama(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static OllamaChatService Ollama(HttpStatusCode status, string body)
    {
        var http = new HttpClient(new FakeOllama(status, body)) { BaseAddress = new Uri("http://localhost/") };
        var options = Options.Create(new LlmOptions { Ollama = new OllamaOptions { ChatModel = "test-model" } });
        return new OllamaChatService(http, options, NullLogger<OllamaChatService>.Instance);
    }

    [Fact]
    public async Task LlmCall_RecordsModelAndTokenUsage_ButNotThePromptOrAnswer()
    {
        using var collector = new SpanCollector();
        var ollama = Ollama(HttpStatusCode.OK,
            $$"""{"message":{"content":"Answer mentioning {{Secret}}"},"prompt_eval_count":42,"eval_count":7,"load_duration":1000000,"prompt_eval_duration":2000000,"eval_duration":3000000}""");

        await ollama.GenerateCompletionAsync($"Prompt with {Secret}", CompletionOptions.Text(50));

        var span = collector.Single("chat test-model");
        Assert.Equal(ActivityKind.Client, span.Kind);
        Assert.Equal("Ollama", span.GetTagItem(Telemetry.Tags.GenAiProvider));
        Assert.Equal(42L, Convert.ToInt64(span.GetTagItem(Telemetry.Tags.GenAiInputTokens)));
        Assert.Equal(7L, Convert.ToInt64(span.GetTagItem(Telemetry.Tags.GenAiOutputTokens)));
        Assert.Equal("ok", span.GetTagItem(Telemetry.Tags.LlmOutcome));
        AssertNothingSensitive(collector.Spans);
    }

    [Fact]
    public async Task FailedLlmCall_IsAnErrorSpan_WithTheExceptionTypeOnly()
    {
        using var collector = new SpanCollector();
        var ollama = Ollama(HttpStatusCode.InternalServerError, $"model crashed while reading {Secret}");

        await Assert.ThrowsAsync<HttpRequestException>(() => ollama.GenerateCompletionAsync("q", CompletionOptions.Text(50)));

        var span = collector.Single("chat test-model");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(typeof(HttpRequestException).FullName, span.GetTagItem(Telemetry.Tags.ErrorType));
        Assert.Contains(span.Events, e => e.Name == "exception");
        AssertNothingSensitive(collector.Spans);
    }

    // ---------------- Approvals ----------------

    [Fact]
    public void ApprovalStore_ProposeAndDecide_AreSpans_WithoutTheDetailsText()
    {
        using var collector = new SpanCollector();
        var store = new ApprovalStore();

        var pending = store.Propose("leave", $"3 days off for {Secret}");
        store.Decide(pending.Id, approve: true);
        store.Decide(pending.Id, approve: true); // double click

        var decides = collector.Spans.Where(s => s.DisplayName == "approval.decide").ToList();
        Assert.Equal(2, decides.Count);
        Assert.Contains(decides, s => (string?)s.GetTagItem(Telemetry.Tags.ApprovalStatus) == "Approved");
        Assert.Contains(decides, s => (string?)s.GetTagItem(Telemetry.Tags.ApprovalStatus) == "NotFound");
        Assert.Equal("Pending", collector.Single("approval.propose").GetTagItem(Telemetry.Tags.ApprovalStatus));
        AssertNothingSensitive(collector.Spans);
    }

    // ---------------- Correlation ----------------

    [Fact]
    public async Task OutgoingHttpCall_CarriesTheTraceId_InTheTraceparentHeader()
    {
        using var collector = new SpanCollector();

        // A real tiny server on a free local port: the header is added by .NET's HTTP stack,
        // exactly as on FlowPilot's calls to the Procurement app.
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        await using var app = builder.Build();
        app.MapGet("/echo", (HttpContext context) => context.Request.Headers["traceparent"].ToString());
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var http = new HttpClient();
        var traceparent = await http.GetStringAsync($"{app.Urls.First()}/echo", TestContext.Current.CancellationToken);

        // 00-{32 hex trace id}-{16 hex parent span id}-{flags}
        Assert.StartsWith($"00-{collector.Root.TraceId.ToHexString()}-", traceparent);
    }

    [Fact]
    public async Task ShadowQueue_KeepsTheTraceContext_OfWhoQueuedTheWork()
    {
        using var collector = new SpanCollector();
        var queue = new ShadowQueue();

        queue.Enqueue(42);

        await foreach (var work in queue.ReadAllAsync(TestContext.Current.CancellationToken))
        {
            Assert.Equal(42, work.RequestId);
            Assert.Equal(collector.Root.TraceId, work.Origin.TraceId);
            break;
        }
    }

    // ---------------- Security processors ----------------

    [Fact]
    public void SensitiveDataProcessor_RemovesSecretsAndContent_KeepsTokenCounts()
    {
        using var collector = new SpanCollector();
        var activity = Telemetry.Source.StartActivity("redaction-test")!;

        activity.SetTag("http.request.header.authorization", "Bearer " + FakeJwt);
        activity.SetTag("url.full", "https://localhost/api/items?api_key=abc123&q=" + Secret);
        activity.SetTag("gen_ai.input.messages", $"[{{\"role\":\"user\",\"content\":\"{Secret}\"}}]");
        activity.SetTag("custom.note", "token inside text " + FakeJwt);
        activity.SetTag("db.password", "hunter2");
        activity.SetTag(Telemetry.Tags.GenAiInputTokens, 12);
        activity.SetStatus(ActivityStatusCode.Error, "Unauthorized for Bearer " + FakeJwt);

        new SensitiveDataProcessor().OnEnd(activity);
        activity.Stop();

        Assert.Null(activity.GetTagItem("http.request.header.authorization"));
        Assert.Null(activity.GetTagItem("gen_ai.input.messages"));
        Assert.Null(activity.GetTagItem("db.password"));
        Assert.Equal("https://localhost/api/items", activity.GetTagItem("url.full"));
        Assert.Equal("token inside text " + SensitiveDataProcessor.Redacted, activity.GetTagItem("custom.note"));
        Assert.Equal(12, activity.GetTagItem(Telemetry.Tags.GenAiInputTokens));
        Assert.Equal(SensitiveDataProcessor.Redacted, activity.StatusDescription);
        AssertNothingSensitive([activity]);
    }

    [Fact]
    public void SensitiveDataProcessor_ReplacesLibraryErrorMessages()
    {
        using var collector = new SpanCollector();

        // The test source stands in for a library (HttpClient, OpenAI SDK...): its status text is an exception message.
        var activity = new ActivitySource("Some.Library").StartActivity("library-call")
                       ?? new Activity("library-call").Start();
        activity.SetStatus(ActivityStatusCode.Error, $"Request failed: body was {Secret}");

        new SensitiveDataProcessor().OnEnd(activity);
        activity.Stop();

        Assert.Equal(ActivityStatusCode.Error, activity.Status);
        Assert.Equal(SensitiveDataProcessor.LibraryErrorDescription, activity.StatusDescription);
    }

    private sealed class CapturingLogExporter : BaseExporter<LogRecord>
    {
        public readonly List<(string? Body, List<KeyValuePair<string, object?>> Attributes)> Logs = new();

        public override ExportResult Export(in Batch<LogRecord> batch)
        {
            foreach (var log in batch)
            {
                Logs.Add((log.Body, log.Attributes?.ToList() ?? new List<KeyValuePair<string, object?>>()));
            }

            return ExportResult.Success;
        }
    }

    [Fact]
    public void SensitiveLogProcessor_KeepsTemplateAndNumbers_DropsTextValues()
    {
        var exporter = new CapturingLogExporter();

        using (var factory = LoggerFactory.Create(logging => logging.AddOpenTelemetry(otel =>
               {
                   otel.IncludeFormattedMessage = false;
                   otel.AddProcessor(new SensitiveLogProcessor());
                   otel.AddProcessor(new SimpleLogRecordExportProcessor(exporter));
               })))
        {
            factory.CreateLogger("Test").LogInformation("Question {Question} took {Ms} ms", Secret, 125);
        }

        var (body, attributes) = Assert.Single(exporter.Logs);
        Assert.Equal("Question {Question} took {Ms} ms", body);
        Assert.Contains(attributes, a => a.Key == "Ms" && Equals(a.Value, 125));
        Assert.DoesNotContain(attributes, a => a.Key == "Question");
    }

    // ---------------- Metrics ----------------

    [Fact]
    public async Task ToolCalls_AreCounted_ByToolAndOutcome()
    {
        var measurements = new ConcurrentQueue<(long Value, Dictionary<string, object?> Tags)>();

        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == Telemetry.SourceName && instrument.Name == "tool.calls")
                {
                    l.EnableMeasurementEvents(instrument);
                }
            }
        };

        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
            measurements.Enqueue((value, tags.ToArray().ToDictionary(t => t.Key, t => t.Value))));
        listener.Start();

        var tools = new AgentToolbox(new Tools(AIFunctionFactory.Create(() => "ok", "metric_probe_tool")), NewRun());
        await tools.InvokeAsync("metric_probe_tool", new Dictionary<string, object?>(), CancellationToken.None);

        Assert.Contains(measurements, m =>
            m.Value == 1
            && Equals(m.Tags[Telemetry.Tags.ToolName], "metric_probe_tool")
            && Equals(m.Tags[Telemetry.Tags.ToolOutcome], "ok"));
    }

    // ---------------- The in-memory viewer ----------------

    [Fact]
    public void InMemoryStore_FindsSlowLlmCalls_AndFailedTools()
    {
        var store = new InMemoryTelemetryStore();
        using var collector = new SpanCollector();

        using (var llm = Telemetry.StartLlmCall("Ollama", "slow-model"))
        {
            Thread.Sleep(30);
            llm.Succeeded(100, 20);
        }

        using (var tool = Telemetry.StartToolCall("broken_tool", "local"))
        {
            tool.Completed("Error: it broke");
        }

        collector.Root.Stop();

        foreach (var span in collector.Spans.Append(collector.Root))
        {
            store.AddSpan(span);
        }

        var slowest = store.Slowest("chat", 5);
        Assert.Equal("chat slow-model", slowest[0].Name);
        Assert.True(slowest[0].DurationMs >= 25);

        var error = Assert.Single(store.Errors(10), s => s.TraceId == collector.Root.TraceId.ToHexString());
        Assert.Equal("tool broken_tool", error.Name);

        var summary = Assert.Single(store.Traces(10));
        Assert.Equal("test-root", summary.RootName);
        Assert.Equal(1, summary.ErrorCount);

        var tree = InMemoryTelemetryStore.RenderTree(store.Trace(summary.TraceId)!.Value.Spans);
        Assert.Contains("└─ test-root", tree);
        Assert.Contains("chat slow-model", tree);
        Assert.Contains("gen_ai.usage.input_tokens=100", tree);
    }
}
