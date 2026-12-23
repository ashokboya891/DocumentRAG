using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Auth;
using DocumentRAG.Services.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.FlowPilot;

/// <summary>
/// Requests waiting for a shadow look. The webhook endpoint answers the Procurement app at once and puts
/// the work here; <see cref="ShadowWorker"/> does it in the background, one at a time.
/// </summary>
public class ShadowQueue
{
    private readonly Channel<ShadowWork> _channel = Channel.CreateUnbounded<ShadowWork>();

    /// <summary>
    /// Stage 9: the current trace context travels WITH the item. A queue breaks the automatic flow of
    /// Activity.Current, so without this the background review could not be connected to the webhook call.
    /// </summary>
    public void Enqueue(int requestId)
    {
        _channel.Writer.TryWrite(new ShadowWork(requestId, Activity.Current?.Context ?? default));
    }

    public IAsyncEnumerable<ShadowWork> ReadAllAsync(CancellationToken ct)
    {
        return _channel.Reader.ReadAllAsync(ct);
    }
}

/// <summary>One queued shadow review, and the trace it was queued from (default when there was none).</summary>
public readonly record struct ShadowWork(int RequestId, ActivityContext Origin);

public class ShadowWorker : BackgroundService
{
    private readonly ShadowQueue _queue;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ShadowWorker> _logger;

    public ShadowWorker(ShadowQueue queue, IServiceScopeFactory scopes, ILogger<ShadowWorker> logger)
    {
        _queue = queue;
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var work in _queue.ReadAllAsync(stoppingToken))
        {
            var requestId = work.RequestId;

            // Stage 9: background work starts its OWN trace (a "consumer" span) with a LINK to the webhook
            // request that queued it. A link, not a parent: the webhook answered long ago, and one webhook
            // trace staying "open" for minutes of background work would be misleading.
            var links = work.Origin == default ? null : new[] { new ActivityLink(work.Origin) };
            using var activity = Telemetry.Source.StartActivity("shadow.review", ActivityKind.Consumer, default(ActivityContext), links: links);
            activity?.SetTag("procurement.request_id", requestId);

            try
            {
                // A new scope per request: its own database context, LLM budget and diary.
                using var scope = _scopes.CreateScope();
                var shadow = scope.ServiceProvider.GetRequiredService<ShadowService>();
                await shadow.SyncAsync(requestId, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                Telemetry.RecordError(activity, ex);
                _logger.LogWarning("Shadow mode could not process request {Id}: {Message}", requestId, ex.Message);
            }
        }
    }
}

/// <summary>Numbers for the dashboard.</summary>
public class ShadowSummary
{
    public string PromptVersion { get; set; } = "";
    public int Total { get; set; }
    public int Compared { get; set; }
    public int Agree { get; set; }
    public int FalseApprovals { get; set; }
    public int FalseRejections { get; set; }
    public int Deferred { get; set; }
    public int WaitingForHuman { get; set; }

    /// <summary>Agree / Compared, in percent. Null until something was compared.</summary>
    public double? AgreementPercent { get; set; }
}

/// <summary>
/// Step 6: shadow mode for one desk (procurement review).
/// The AI reviews the same content the human reviews, stores its decision APART, and when the human decides,
/// both are compared. It reads the app with a read-only "auditor" token: it cannot change anything.
/// </summary>
public class ShadowService
{
    private readonly FlowPilotDbContext _db;
    private readonly ProcurementClient _procurement;
    private readonly TokenService _tokens;
    private readonly ShadowReviewer _reviewer;
    private readonly ShadowOptions _options;
    private readonly string _model;

    public ShadowService(
        FlowPilotDbContext db,
        ProcurementClient procurement,
        TokenService tokens,
        ShadowReviewer reviewer,
        IOptions<FlowPilotOptions> options,
        IOptions<LlmOptions> llm)
    {
        _db = db;
        _procurement = procurement;
        _tokens = tokens;
        _reviewer = reviewer;
        _options = options.Value.Shadow;

        if (llm.Value.Provider == LlmProviders.Claude)
        {
            _model = "Claude " + llm.Value.Claude.Model;
        }
        else
        {
            _model = "Ollama " + llm.Value.Ollama.ChatModel;
        }
    }

    /// <summary>
    /// Brings one request up to date: the AI evaluates the current content (if it reached this desk and is not
    /// evaluated yet), then every human decision at this desk is matched to the AI evaluation of the same content.
    /// Safe to run many times.
    /// </summary>
    public async Task SyncAsync(int requestId, CancellationToken ct)
    {
        if (!_options.Enabled)
        {
            return;
        }

        var token = _tokens.CreateServiceToken("flowpilot-shadow", new List<string> { "auditor" });

        var request = await _procurement.GetRequestAsync(requestId, token, ct);

        if (request == null)
        {
            return;
        }

        var history = await _procurement.GetHistoryAsync(requestId, token, ct);

        // 1. The AI looks, if the CURRENT content is (or was) at this desk.
        var decidedHereOnCurrentContent = false;

        foreach (var record in history)
        {
            if (record.Stage == _options.Stage && record.ContentVersion == request.ContentVersion)
            {
                decidedHereOnCurrentContent = true;
            }
        }

        if (request.Stage == _options.Stage || decidedHereOnCurrentContent)
        {
            await EvaluateIfNewAsync(request, ct);
        }

        // 2. Match each human decision at this desk with the AI evaluation of the SAME content version.
        foreach (var record in history)
        {
            if (record.Stage != _options.Stage)
            {
                continue;
            }

            var evaluation = await _db.ShadowEvaluations.FirstOrDefaultAsync(
                e => e.RequestId == requestId && e.Stage == _options.Stage && e.ContentVersion == record.ContentVersion, ct);

            // No AI evaluation of that version (e.g. content changed before FlowPilot saw it): nothing fair to compare.
            if (evaluation == null || evaluation.HumanDecision != null)
            {
                continue;
            }

            evaluation.HumanDecision = record.Decision;
            evaluation.HumanReason = record.Reason;
            evaluation.HumanDecidedBy = record.DecidedByName;
            evaluation.HumanDecidedAt = record.DecidedAt;
            evaluation.Outcome = ShadowOutcome.Compare(evaluation.AiDecision, record.Decision);
        }

        await _db.SaveChangesAsync(ct);
    }

    /// <summary>Queues every request the auditor token can see (all of them).</summary>
    public async Task<int> QueueAllAsync(ShadowQueue queue, CancellationToken ct)
    {
        var token = _tokens.CreateServiceToken("flowpilot-shadow", new List<string> { "auditor" });
        var list = await _procurement.ListAsync(token, ct);

        foreach (var request in list)
        {
            queue.Enqueue(request.Id);
        }

        return list.Count;
    }

    public async Task<List<ShadowSummary>> SummaryAsync(CancellationToken ct)
    {
        var evaluations = await _db.ShadowEvaluations.AsNoTracking().ToListAsync(ct);

        // One summary per prompt version: results of different checklists are never mixed.
        var byVersion = new Dictionary<string, ShadowSummary>();

        foreach (var evaluation in evaluations)
        {
            if (!byVersion.TryGetValue(evaluation.PromptVersion, out var summary))
            {
                summary = new ShadowSummary { PromptVersion = evaluation.PromptVersion };
                byVersion[evaluation.PromptVersion] = summary;
            }

            summary.Total++;

            if (evaluation.Outcome == ShadowOutcome.Agree)
            {
                summary.Agree++;
            }
            else if (evaluation.Outcome == ShadowOutcome.FalseApproval)
            {
                summary.FalseApprovals++;
            }
            else if (evaluation.Outcome == ShadowOutcome.FalseRejection)
            {
                summary.FalseRejections++;
            }
            else if (evaluation.Outcome == ShadowOutcome.Deferred)
            {
                summary.Deferred++;
            }
            else
            {
                summary.WaitingForHuman++;
            }
        }

        var result = new List<ShadowSummary>();

        foreach (var summary in byVersion.Values)
        {
            summary.Compared = summary.Agree + summary.FalseApprovals + summary.FalseRejections;

            if (summary.Compared > 0)
            {
                summary.AgreementPercent = Math.Round(100.0 * summary.Agree / summary.Compared, 1);
            }

            result.Add(summary);
        }

        return result;
    }

    public async Task<List<ShadowEvaluation>> ListAsync(CancellationToken ct)
    {
        return await _db.ShadowEvaluations.AsNoTracking()
            .OrderByDescending(e => e.RequestId)
            .ThenByDescending(e => e.ContentVersion)
            .Take(200)
            .ToListAsync(ct);
    }

    private async Task EvaluateIfNewAsync(ProcurementRequest request, CancellationToken ct)
    {
        var exists = await _db.ShadowEvaluations.AnyAsync(
            e => e.RequestId == request.Id && e.Stage == _options.Stage && e.ContentVersion == request.ContentVersion, ct);

        if (exists)
        {
            return;
        }

        var snapshot = ShadowSnapshot.From(request);
        var json = JsonSerializer.Serialize(snapshot);
        var verdict = await _reviewer.ReviewAsync(snapshot, ct);

        _db.ShadowEvaluations.Add(new ShadowEvaluation
        {
            RequestId = request.Id,
            Stage = _options.Stage,
            ContentVersion = request.ContentVersion,
            SnapshotJson = json,
            SnapshotHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))),
            AiDecision = verdict.Decision,
            AiReasons = string.Join("\n", verdict.Reasons),
            CheckedBy = verdict.CheckedBy,
            PromptVersion = _options.PromptVersion,
            Model = verdict.CheckedBy == "rules" ? "none (rules only)" : _model,
            EvaluatedAt = DateTimeOffset.UtcNow,
            Outcome = ShadowOutcome.Compare(verdict.Decision, null)
        });

        await _db.SaveChangesAsync(ct);
    }
}
