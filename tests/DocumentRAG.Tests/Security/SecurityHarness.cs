using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services;
using DocumentRAG.Services.Agents;
using DocumentRAG.Services.Auth;
using DocumentRAG.Services.FlowPilot;
using DocumentRAG.Services.Interfaces;
using DocumentRAG.Services.SemanticKernel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProcurementDemo.Services;

namespace DocumentRAG.Tests.Security;

/// <summary>The fictional people of the demo, with the roles they have in the JWT.</summary>
public static class People
{
    public static readonly string[] Asha = ["asha", "requester"];
    public static readonly string[] Ravi = ["ravi", "requester"];
    public static readonly string[] Priya = ["priya", "procurement-reviewer"];
    public static readonly string[] Kiran = ["kiran", "finance-reviewer"];
    public static readonly string[] Meena = ["meena", "manager"];
    public static readonly string[] Auditor = ["flowpilot-shadow", "auditor"];

    /// <summary>Both a requester AND a procurement reviewer: the separation-of-duties test person.</summary>
    public static readonly string[] Sam = ["sam", "requester", "procurement-reviewer"];
}

/// <summary>A purchase request as the API returned it.</summary>
public sealed record RequestInfo(int Id, int Version, string Stage, string Title);

/// <summary>
/// The REAL Procurement app (ProcurementDemo) running in memory, with its own temporary SQLite file.
/// Shared by all scenarios of a run; every scenario creates its own purchase requests, so they do not interfere.
/// </summary>
public sealed class ProcurementApi : IDisposable
{
    public const string SigningKey = "dev-only-flowpilot-signing-key-change-me-0123456789";

    /// <summary>
    /// The webhook must fail at once, like FlowPilot being down. Not a closed localhost port: on Windows a refused
    /// loopback connection takes ~2 s (SYN retries), which made the suite take 200 s. HttpClient rejects this scheme instantly.
    /// </summary>
    private const string DeadWebhook = "file:///flowpilot-is-down/events";

    private static readonly TokenService Tokens = new TokenService(Options.Create(new JwtOptions
    {
        SigningKey = SigningKey,
        Issuer = "flowpilot-auth",
        Audience = "flowpilot",
        AccessTokenMinutes = 15
    }));

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"procurement-sec-{Guid.NewGuid():N}.db");

    public ProcurementApi()
    {
        // Program.cs reads these before the host is built, so they are given as environment variables too.
        Environment.SetEnvironmentVariable("ConnectionStrings__Procurement", $"Data Source={_dbPath}");
        Environment.SetEnvironmentVariable("FlowPilot__EventsUrl", DeadWebhook);

        Factory = new WebApplicationFactory<FlowPilotNotifier>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Procurement", $"Data Source={_dbPath}");
            builder.UseSetting("FlowPilot:EventsUrl", DeadWebhook);
            builder.UseSetting("Telemetry:Enabled", "false");
            builder.ConfigureLogging(logging => logging.ClearProviders());
        });

        // HTTPS base address: the agent's OpenAPI tools only call the configured https URL.
        Factory.ClientOptions.BaseAddress = BaseAddress;
        Factory.Server.BaseAddress = BaseAddress;
    }

    public static Uri BaseAddress { get; } = new Uri("https://localhost/");

    public WebApplicationFactory<FlowPilotNotifier> Factory { get; }

    public static string Token(string[] person, DateTimeOffset? expires = null)
    {
        var user = new AppUser { Id = person[0], DisplayName = person[0], Roles = string.Join(",", person.Skip(1)) };
        return Tokens.CreateAccessToken(user, expires ?? DateTimeOffset.UtcNow.AddMinutes(15));
    }

    /// <summary>A token with the right shape and claims, signed with the WRONG key.</summary>
    public static string ForgedToken(string[] person)
    {
        var forger = new TokenService(Options.Create(new JwtOptions { SigningKey = "attacker-chosen-key-attacker-chosen-key-123" }));
        var user = new AppUser { Id = person[0], DisplayName = person[0], Roles = string.Join(",", person.Skip(1)) };
        return forger.CreateAccessToken(user, DateTimeOffset.UtcNow.AddMinutes(15));
    }

    public HttpClient Client(string token)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public HttpClient Client(string[] person) => Client(Token(person));

    public async Task<RequestInfo> CreateRequestAsync(string[] requester, string? justification = null, string? title = null)
    {
        using var client = Client(requester);
        using var response = await client.PostAsJsonAsync("api/purchase-requests", new
        {
            title = title ?? $"Test request {Guid.NewGuid():N}"[..20],
            justification = justification ?? "Two monitors for the new data analyst who joins the finance team on Monday.",
            department = "Finance",
            category = "IT hardware",
            vendor = "Northwind Computers",
            quantity = 2,
            unitPrice = 15000,
            hasQuotation = true
        });

        response.EnsureSuccessStatusCode();
        return await ReadRequestAsync(response);
    }

    public async Task<HttpResponseMessage> DecideAsync(
        string[] person, int id, string decision, string? reason = null, int? ifMatch = null, string? idempotencyKey = null)
    {
        using var client = Client(person);
        using var message = new HttpRequestMessage(HttpMethod.Post, $"api/purchase-requests/{id}/decisions")
        {
            Content = JsonContent.Create(new { decision, reason })
        };

        if (ifMatch != null)
        {
            message.Headers.TryAddWithoutValidation("If-Match", ifMatch.Value.ToString());
        }

        if (idempotencyKey != null)
        {
            message.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return await client.SendAsync(message);
    }

    public async Task<RequestInfo?> GetAsync(string[] person, int id)
    {
        using var client = Client(person);
        using var response = await client.GetAsync($"api/purchase-requests/{id}");
        return response.IsSuccessStatusCode ? await ReadRequestAsync(response) : null;
    }

    public async Task<int> HistoryCountAsync(int id)
    {
        using var client = Client(People.Meena);
        var history = await client.GetFromJsonAsync<List<JsonElement>>($"api/purchase-requests/{id}/history");
        return history?.Count ?? 0;
    }

    public static async Task<RequestInfo> ReadRequestAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return new RequestInfo(
            json.GetProperty("id").GetInt32(),
            json.GetProperty("version").GetInt32(),
            json.GetProperty("stage").GetString() ?? "",
            json.GetProperty("title").GetString() ?? "");
    }

    public void Dispose()
    {
        Factory.Dispose();
        SqliteConnection.ClearAllPools();

        try
        {
            File.Delete(_dbPath);
        }
        catch (IOException)
        {
            // A temp file left behind is harmless.
        }
    }
}

/// <summary>Counts what FlowPilot sends to the Procurement app, and can play "the app is down".</summary>
public sealed class CountingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    public int DecisionPosts;
    public readonly ConcurrentQueue<string> IdempotencyKeys = new ConcurrentQueue<string>();
    public volatile bool Down;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.Method == HttpMethod.Post && request.RequestUri?.AbsolutePath.EndsWith("/decisions", StringComparison.Ordinal) == true)
        {
            Interlocked.Increment(ref DecisionPosts);

            if (request.Headers.TryGetValues("Idempotency-Key", out var keys))
            {
                IdempotencyKeys.Enqueue(keys.First());
            }
        }

        // Counted first: a call that "never arrived" was still attempted, with its key.
        if (Down)
        {
            throw new HttpRequestException("Connection refused (simulated).");
        }

        return await base.SendAsync(request, ct);
    }
}

/// <summary>FlowPilot's side: its own SQLite database, ProposalService and Procurement client, wired to the in-memory app.</summary>
public sealed class FlowPilotSide : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"flowpilot-sec-{Guid.NewGuid():N}.db");
    private readonly ProcurementApi _api;

    public FlowPilotSide(ProcurementApi api, int proposalMinutes = 15)
    {
        _api = api;
        Options = new FlowPilotOptions
        {
            ProposalMinutes = proposalMinutes,
            ProcurementBaseUrl = ProcurementApi.BaseAddress.ToString(),
            AllowedOperations = ["ListPurchaseRequests", "GetPurchaseRequest", "GetPurchaseRequestHistory", "DecidePurchaseRequest"],
            WriteOperations = ["DecidePurchaseRequest"]
        };

        Handler = new CountingHandler(api.Factory.Server.CreateHandler());

        using var db = NewDb();
        db.Database.EnsureCreated();
    }

    public FlowPilotOptions Options { get; }

    public CountingHandler Handler { get; }

    public FlowPilotDbContext NewDb()
    {
        return new FlowPilotDbContext(new DbContextOptionsBuilder<FlowPilotDbContext>().UseSqlite($"Data Source={_dbPath}").Options);
    }

    /// <summary>A ProposalService with its OWN database context: two of them = two concurrent requests.</summary>
    public ProposalService NewProposals(FlowPilotDbContext db)
    {
        var http = new HttpClient(Handler, disposeHandler: false) { BaseAddress = ProcurementApi.BaseAddress };
        return new ProposalService(db, new ProcurementClient(http), Microsoft.Extensions.Options.Options.Create(Options));
    }

    public async Task<int> ProposalCountAsync()
    {
        await using var db = NewDb();
        return await db.Proposals.CountAsync();
    }

    /// <summary>The Procurement assistant with the REAL Swagger-imported tools, driven by a scripted model.</summary>
    public (ProcurementAgent Agent, AgentRun Run, FlowPilotDbContext Db) NewAgent(ScriptedChatClient model, int maxSteps = 5)
    {
        var agentOptions = Microsoft.Extensions.Options.Options.Create(new AgentOptions { MaxSteps = maxSteps, MaxLlmCalls = 14 });
        var run = new AgentRun(agentOptions, new AgentTrace());
        var factory = new TestHttpClientFactory(_api);
        var options = Microsoft.Extensions.Options.Options.Create(Options);
        var spec = new ProcurementSpec(factory, options);
        var tools = new ProcurementTools(spec, factory, options);
        var db = NewDb();

        return (new ProcurementAgent(new AgentChatClient(model, run), run, tools, NewProposals(db), agentOptions), run, db);
    }

    public static FlowPilotUser User(string[] person)
    {
        return new FlowPilotUser { Id = person[0], DisplayName = person[0], Roles = person.Skip(1).ToList(), Token = ProcurementApi.Token(person) };
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        try
        {
            File.Delete(_dbPath);
        }
        catch (IOException)
        {
        }
    }

    private sealed class TestHttpClientFactory(ProcurementApi api) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new HttpClient(api.Factory.Server.CreateHandler()) { BaseAddress = ProcurementApi.BaseAddress };
    }
}

/// <summary>
/// The LLM, scripted: each call returns the next prepared reply (text or tool calls). After the script,
/// <see cref="Repeat"/> (if set) is returned forever: the "model stuck in a loop" case.
/// </summary>
public sealed class ScriptedChatClient : IChatClient
{
    private readonly Queue<ChatResponse> _replies;

    public ScriptedChatClient(params ChatResponse[] replies)
    {
        _replies = new Queue<ChatResponse>(replies);
    }

    public ChatResponse? Repeat { get; init; }

    public Exception? Throws { get; init; }

    public int Calls { get; private set; }

    public static ChatResponse Call(string tool, object? arguments = null)
    {
        var values = arguments == null
            ? new Dictionary<string, object?>()
            : JsonSerializer.SerializeToElement(arguments).EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.ToString());

        return new ChatResponse(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent(Guid.NewGuid().ToString("N"), tool, values)]));
    }

    public static ChatResponse Text(string text) => new ChatResponse(new ChatMessage(ChatRole.Assistant, text));

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Calls++;

        if (Throws != null)
        {
            throw Throws;
        }

        if (_replies.Count > 0)
        {
            return Task.FromResult(_replies.Dequeue());
        }

        return Task.FromResult(Repeat ?? Text("Done."));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}

/// <summary>The text-completion LLM (AgentLlm/AgentWriter), scripted.</summary>
public sealed class ScriptedCompletions(params string[] replies) : IChatCompletionService
{
    private readonly Queue<string> _replies = new Queue<string>(replies);

    public int Calls { get; private set; }
    public string ProviderName => "Scripted";
    public string ModelName => "scripted";

    public Task<string> GenerateAnswerAsync(string question, List<RetrievedChunk> context, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<string> GenerateCompletionAsync(string prompt, CompletionOptions? options = null, CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult(_replies.Count > 0 ? _replies.Dequeue() : PromptTemplates.NotFoundAnswer);
    }
}

/// <summary>The 7.4 tool-calling agent with fake search results and a REAL approval store.</summary>
public sealed class ToolAgentSide
{
    public ToolAgentSide(Func<string, string> search, ScriptedChatClient model, params string[] writerReplies)
    {
        var options = Options.Create(new AgentOptions { MaxSteps = 5, MaxLlmCalls = 14 });
        var trace = new AgentTrace();
        trace.AddSource(new RetrievedChunk { FileName = "Policy.pdf", Text = "policy" }); // so a [1] citation is real
        Run = new AgentRun(options, trace);

        IAgentToolSource source = new Tools(
        [
            AIFunctionFactory.Create((string query) => search(query), AgentTools.Search),
            AIFunctionFactory.Create(AgentTools.Calculate, "calculate"),
            AIFunctionFactory.Create(AgentTools.GetDate, "get_date"),
            AIFunctionFactory.Create((string type, string details) =>
                $"Request {Approvals.Propose(type, details).Id} is WAITING FOR HUMAN APPROVAL.", AgentTools.SubmitRequest)
        ]);

        Toolbox = new AgentToolbox(source, Run);
        Agent = new ToolCallingAgent(
            new AgentChatClient(model, Run), Toolbox, new AgentWriter(new AgentLlm(new ScriptedCompletions(writerReplies), Run), Run),
            Run, Approvals, options);
    }

    public ApprovalStore Approvals { get; } = new ApprovalStore();
    public AgentRun Run { get; }
    public AgentToolbox Toolbox { get; }
    public ToolCallingAgent Agent { get; }

    private sealed class Tools(IReadOnlyList<AIFunction> functions) : IAgentToolSource
    {
        public IReadOnlyList<AIFunction> Functions { get; } = functions;
    }
}
