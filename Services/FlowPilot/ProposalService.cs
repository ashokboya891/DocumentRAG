using DocumentRAG.Models.Options;
using DocumentRAG.Services.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.FlowPilot;

/// <summary>Either the proposal, or why it could not be made (the model reads this and tells the user).</summary>
public class ProposeOutcome
{
    public ActionProposal? Proposal { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// Step 5: a write action in three moves.
///   1. PROPOSE: the agent prepares it. We store the request's version the user is looking at. Nothing runs.
///   2. CONFIRM: the same user clicks Confirm. Only one click can win (Pending -> Executing in one SQL update).
///   3. EXECUTE: plain C# calls the Procurement API with If-Match (version) + Idempotency-Key.
///      Changed since? 409 -> "Stale", nothing done. Sent twice? The app applies it once.
/// The app's own rules (role, separation of duties) still decide at the end: a confirmation never bypasses them.
/// </summary>
public class ProposalService
{
    public const string DecideOperation = "DecidePurchaseRequest";

    /// <summary>Same limit as the Procurement app's DecisionInput.Reason.</summary>
    public const int MaxReasonLength = 500;

    private readonly FlowPilotDbContext _db;
    private readonly ProcurementClient _procurement;
    private readonly FlowPilotOptions _options;

    public ProposalService(FlowPilotDbContext db, ProcurementClient procurement, IOptions<FlowPilotOptions> options)
    {
        _db = db;
        _procurement = procurement;
        _options = options.Value;
    }

    public async Task<ProposeOutcome> ProposeDecisionAsync(
        string userId, string userToken, int requestId, string? decision, string? reason, CancellationToken ct)
    {
        // Stage 9: ids and the decision TYPE only. Never the reason text, the title or the token.
        using var activity = Telemetry.StartApproval("propose");
        activity?.SetTag("procurement.request_id", requestId);

        var outcome = await ProposeCoreAsync(userId, userToken, requestId, decision, reason, ct);

        if (outcome.Proposal != null)
        {
            activity?.SetTag(Telemetry.Tags.ApprovalId, outcome.Proposal.Id);
            activity?.SetTag(Telemetry.Tags.ApprovalDecision, outcome.Proposal.Decision);
            Telemetry.EndApproval(activity, "propose", ProposalStatus.Pending);
        }
        else
        {
            // A refused proposal (bad decision, missing reason, unknown request) is the model's or user's
            // mistake, not a system failure: counted, but the span stays OK.
            Telemetry.EndApproval(activity, "propose", "Invalid");
        }

        return outcome;
    }

    private async Task<ProposeOutcome> ProposeCoreAsync(
        string userId, string userToken, int requestId, string? decision, string? reason, CancellationToken ct)
    {
        var cleanDecision = NormalizeDecision(decision);

        if (cleanDecision == null)
        {
            return new ProposeOutcome { Error = "Error: decision must be Approve, SendBack or Reject." };
        }

        if (cleanDecision != "Approve" && string.IsNullOrWhiteSpace(reason))
        {
            return new ProposeOutcome { Error = $"Error: {cleanDecision} needs a reason. Ask the user for the reason." };
        }

        // The Procurement app accepts at most 500 characters. Refuse now, instead of a proposal the user confirms
        // and that then fails: a model can also pad the reason with text it read somewhere.
        if (reason != null && reason.Trim().Length > MaxReasonLength)
        {
            return new ProposeOutcome { Error = $"Error: the reason is too long (at most {MaxReasonLength} characters)." };
        }

        // Read the request AS THE USER: what they can see is what they decide on.
        var request = await _procurement.GetRequestAsync(requestId, userToken, ct);

        if (request == null)
        {
            return new ProposeOutcome { Error = $"Error: purchase request {requestId} was not found, or this user may not see it." };
        }

        var now = DateTimeOffset.UtcNow;

        var proposal = new ActionProposal
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 8),
            UserId = userId,
            Operation = DecideOperation,
            RequestId = request.Id,
            RequestTitle = request.Title,
            Decision = cleanDecision,
            Reason = reason?.Trim() ?? "",
            RequestVersion = request.Version,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Status = ProposalStatus.Pending,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(_options.ProposalMinutes)
        };

        _db.Proposals.Add(proposal);
        await _db.SaveChangesAsync(ct);

        return new ProposeOutcome { Proposal = proposal };
    }

    public async Task<List<ActionProposal>> ListForUserAsync(string userId, CancellationToken ct)
    {
        return await _db.Proposals.AsNoTracking()
            .Where(p => p.UserId == userId)
            .OrderByDescending(p => p.CreatedAt)
            .Take(20)
            .ToListAsync(ct);
    }

    /// <summary>Returns the proposal after the attempt, or null when it is not this user's.</summary>
    public async Task<ActionProposal?> ConfirmAsync(string proposalId, string userId, string userToken, CancellationToken ct)
    {
        // Stage 9: the span covers claim -> HTTP call to the Procurement app -> final status.
        using var activity = Telemetry.StartApproval("confirm", proposalId);

        try
        {
            var result = await ConfirmCoreAsync(proposalId, userId, userToken, activity, ct);
            var status = result?.Status ?? "NotFound";

            // Failed = we do not know if it arrived: a real failure. Stale / Refused = the app said no, by design.
            Telemetry.EndApproval(activity, "confirm", status, failed: status == ProposalStatus.Failed);
            return result;
        }
        catch (Exception ex)
        {
            Telemetry.RecordError(activity, ex);
            Telemetry.EndApproval(activity, "confirm", "Error", failed: true);
            throw;
        }
    }

    private async Task<ActionProposal?> ConfirmCoreAsync(
        string proposalId, string userId, string userToken, System.Diagnostics.Activity? activity, CancellationToken ct)
    {
        var proposal = await _db.Proposals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == proposalId && p.UserId == userId, ct);

        if (proposal == null)
        {
            return null;
        }

        activity?.SetTag(Telemetry.Tags.ApprovalDecision, proposal.Decision);
        activity?.SetTag("procurement.request_id", proposal.RequestId);

        // A retry: the earlier attempt failed (no answer). Same Idempotency-Key, so it is safe; count it.
        var isRetry = proposal.Status == ProposalStatus.Failed;
        activity?.SetTag(Telemetry.Tags.ApprovalRetry, isRetry);

        if (isRetry)
        {
            Telemetry.Retries.Add(1, new KeyValuePair<string, object?>(Telemetry.Tags.Operation, "approval.confirm"));
        }

        // Failed = "we don't know if it arrived". Trying again is safe: the Idempotency-Key stays the same,
        // so the Procurement app applies it at most once.
        if (proposal.Status != ProposalStatus.Pending && proposal.Status != ProposalStatus.Failed)
        {
            return proposal;
        }

        if (proposal.ExpiresAt < DateTimeOffset.UtcNow)
        {
            await FinishAsync(proposalId, ProposalStatus.Expired, "It waited too long. Ask again.", ct);
            return await ReloadAsync(proposalId, ct);
        }

        // One SQL statement: "set Executing WHERE still Pending (or Failed)". Two clicks at once: only one gets 1 row.
        var won = await _db.Proposals
            .Where(p => p.Id == proposalId && (p.Status == ProposalStatus.Pending || p.Status == ProposalStatus.Failed))
            .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.Status, ProposalStatus.Executing), ct);

        if (won == 0)
        {
            // Another click got there first: an EVENT on the span, the moment it happened.
            activity?.AddEvent(new System.Diagnostics.ActivityEvent("approval.lost_race"));
            return await ReloadAsync(proposalId, ct);
        }

        activity?.AddEvent(new System.Diagnostics.ActivityEvent("approval.claimed"));

        ProcurementReply reply;

        try
        {
            reply = await _procurement.DecideAsync(
                proposal.RequestId, proposal.Decision, proposal.Reason,
                proposal.RequestVersion, proposal.IdempotencyKey, userToken, ct);
        }
        catch (HttpRequestException ex)
        {
            Telemetry.RecordError(activity, ex);

            // Unknown whether it arrived. Safe to retry later: the same Idempotency-Key is applied only once.
            await FinishAsync(proposalId, ProposalStatus.Failed, $"The Procurement app did not answer: {ex.Message}", ct);
            return await ReloadAsync(proposalId, ct);
        }

        var status = ProposalStatus.Failed;

        if (reply.StatusCode >= 200 && reply.StatusCode < 300)
        {
            status = ProposalStatus.Executed;
        }
        else if (reply.StatusCode == 409)
        {
            status = ProposalStatus.Stale;
        }
        else if (reply.StatusCode == 403 || reply.StatusCode == 400 || reply.StatusCode == 404)
        {
            status = ProposalStatus.Refused;
        }

        // The status code only: the body can contain request details.
        activity?.SetTag("procurement.response_status", reply.StatusCode);

        await FinishAsync(proposalId, status, reply.Body, ct);
        return await ReloadAsync(proposalId, ct);
    }

    public async Task<ActionProposal?> CancelAsync(string proposalId, string userId, CancellationToken ct)
    {
        using var activity = Telemetry.StartApproval("cancel", proposalId);
        var result = await CancelCoreAsync(proposalId, userId, ct);
        Telemetry.EndApproval(activity, "cancel", result?.Status ?? "NotFound");
        return result;
    }

    private async Task<ActionProposal?> CancelCoreAsync(string proposalId, string userId, CancellationToken ct)
    {
        DateTimeOffset? now = DateTimeOffset.UtcNow;

        await _db.Proposals
            .Where(p => p.Id == proposalId && p.UserId == userId && p.Status == ProposalStatus.Pending)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Status, ProposalStatus.Cancelled)
                .SetProperty(p => p.FinishedAt, now), ct);

        var proposal = await ReloadAsync(proposalId, ct);

        if (proposal == null || proposal.UserId != userId)
        {
            return null;
        }

        return proposal;
    }

    private async Task FinishAsync(string proposalId, string status, string message, CancellationToken ct)
    {
        if (message.Length > 1000)
        {
            message = message.Substring(0, 1000);
        }

        DateTimeOffset? now = DateTimeOffset.UtcNow;

        await _db.Proposals
            .Where(p => p.Id == proposalId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Status, status)
                .SetProperty(p => p.ResultMessage, message)
                .SetProperty(p => p.FinishedAt, now), ct);
    }

    private async Task<ActionProposal?> ReloadAsync(string proposalId, CancellationToken ct)
    {
        return await _db.Proposals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == proposalId, ct);
    }

    private static string? NormalizeDecision(string? value)
    {
        if (value == null)
        {
            return null;
        }

        var compact = value.Replace(" ", "").Replace("_", "").Replace("-", "").ToLowerInvariant();

        if (compact == "approve" || compact == "approved")
        {
            return "Approve";
        }

        if (compact == "sendback" || compact == "return" || compact == "returned")
        {
            return "SendBack";
        }

        if (compact == "reject" || compact == "rejected")
        {
            return "Reject";
        }

        return null;
    }
}
