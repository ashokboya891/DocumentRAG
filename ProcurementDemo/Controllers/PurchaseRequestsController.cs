using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProcurementDemo.Data;
using ProcurementDemo.Models;
using ProcurementDemo.Services;
using ProcurementDemo.Workflow;

namespace ProcurementDemo.Controllers;

/// <summary>
/// Purchase requests. Every endpoint works for the SIGNED-IN person only (JWT): it shows them only what
/// they may see and lets them do only what their role allows. FlowPilot's agent calls these same endpoints
/// with the user's own token, so it can never do more than the user could.
/// </summary>
[ApiController]
[Authorize]
[Route("api/purchase-requests")]
public class PurchaseRequestsController : ControllerBase
{
    private readonly ProcurementDbContext _db;
    private readonly FlowPilotNotifier _notifier;

    public PurchaseRequestsController(ProcurementDbContext db, FlowPilotNotifier notifier)
    {
        _db = db;
        _notifier = notifier;
    }

    /// <summary>
    /// Lists the purchase requests the signed-in user may see: requesters see their own requests, reviewers
    /// see the requests waiting at their desk and the ones they decided, managers see all.
    /// </summary>
    /// <param name="stage">Optional: only requests at this stage (ProcurementReview, FinanceReview, ManagerApproval, Returned, Approved, Rejected).</param>
    [HttpGet(Name = "ListPurchaseRequests")]
    public async Task<ActionResult<List<PurchaseRequestSummary>>> List([FromQuery] string? stage, CancellationToken ct)
    {
        var all = await _db.PurchaseRequests.AsNoTracking().OrderByDescending(r => r.Id).ToListAsync(ct);
        var decidedByMe = await DecidedByMeAsync(ct);

        var result = new List<PurchaseRequestSummary>();

        foreach (var request in all)
        {
            if (!CanSee(request, decidedByMe))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(stage) && !request.Stage.Equals(stage, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            result.Add(new PurchaseRequestSummary
            {
                Id = request.Id,
                Title = request.Title,
                RequesterName = request.RequesterName,
                Stage = request.Stage,
                Total = request.Total,
                UpdatedAt = request.UpdatedAt
            });
        }

        return result;
    }

    /// <summary>Gets all details of one purchase request (amounts, vendor, justification, stage, version).</summary>
    /// <param name="id">The purchase request number, e.g. 7.</param>
    [HttpGet("{id:int}", Name = "GetPurchaseRequest")]
    public async Task<ActionResult<PurchaseRequestDetails>> Get(int id, CancellationToken ct)
    {
        var request = await FindVisibleAsync(id, ct);

        if (request == null)
        {
            return NotFound(new { error = $"Purchase request {id} was not found, or you may not see it." });
        }

        return ToDetails(request);
    }

    /// <summary>Gets the decision history of one purchase request: who decided what, at which stage, and why.</summary>
    /// <param name="id">The purchase request number, e.g. 7.</param>
    [HttpGet("{id:int}/history", Name = "GetPurchaseRequestHistory")]
    public async Task<ActionResult<List<DecisionDetails>>> History(int id, CancellationToken ct)
    {
        var request = await FindVisibleAsync(id, ct);

        if (request == null)
        {
            return NotFound(new { error = $"Purchase request {id} was not found, or you may not see it." });
        }

        var records = await _db.Decisions.AsNoTracking()
            .Where(d => d.PurchaseRequestId == id)
            .OrderBy(d => d.Id)
            .ToListAsync(ct);

        var result = new List<DecisionDetails>();

        foreach (var record in records)
        {
            result.Add(new DecisionDetails
            {
                Stage = record.Stage,
                ContentVersion = record.ContentVersion,
                Decision = record.Decision,
                Reason = record.Reason,
                DecidedById = record.DecidedById,
                DecidedByName = record.DecidedByName,
                DecidedAt = record.DecidedAt
            });
        }

        return result;
    }

    /// <summary>Creates a new purchase request. Only for requesters.</summary>
    [HttpPost(Name = "CreatePurchaseRequest")]
    [Authorize(Roles = Roles.Requester)]
    public async Task<ActionResult<PurchaseRequestDetails>> Create(PurchaseRequestInput input, CancellationToken ct)
    {
        var problems = RequestRules.CheckInput(input);

        if (problems.Count > 0)
        {
            return BadRequest(new { problems });
        }

        var now = DateTimeOffset.UtcNow;

        var request = new PurchaseRequest
        {
            RequesterId = CurrentUser.Id(User),
            RequesterName = CurrentUser.Name(User),
            Stage = Stages.ProcurementReview,
            CreatedAt = now,
            UpdatedAt = now
        };

        CopyInput(input, request);

        _db.PurchaseRequests.Add(request);
        await _db.SaveChangesAsync(ct);

        await _notifier.SendAsync(new WorkflowEvent
        {
            Type = "RequestAtStage",
            RequestId = request.Id,
            Stage = request.Stage,
            ContentVersion = request.ContentVersion
        });

        return CreatedAtRoute("GetPurchaseRequest", new { id = request.Id }, ToDetails(request));
    }

    /// <summary>
    /// The requester fixes a Returned request and sends it back to the desk that returned it.
    /// Needs the If-Match header with the version the requester saw.
    /// </summary>
    /// <param name="id">The purchase request number.</param>
    [HttpPut("{id:int}", Name = "ResubmitPurchaseRequest")]
    [Authorize(Roles = Roles.Requester)]
    public async Task<ActionResult<PurchaseRequestDetails>> Resubmit(int id, PurchaseRequestInput input, CancellationToken ct)
    {
        var request = await _db.PurchaseRequests.FirstOrDefaultAsync(r => r.Id == id, ct);

        if (request == null || request.RequesterId != CurrentUser.Id(User))
        {
            return NotFound(new { error = $"Purchase request {id} was not found, or it is not yours." });
        }

        if (request.Stage != Stages.Returned)
        {
            return Conflict(new { error = $"Only a Returned request can be resubmitted; this one is at {request.Stage}." });
        }

        var versionProblem = CheckIfMatch(request);

        if (versionProblem != null)
        {
            return versionProblem;
        }

        var problems = RequestRules.CheckInput(input);

        if (problems.Count > 0)
        {
            return BadRequest(new { problems });
        }

        CopyInput(input, request);
        request.Stage = request.ReturnedFromStage ?? Stages.ProcurementReview;
        request.ReturnedFromStage = null;
        request.ContentVersion++;
        request.Version++;
        request.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);

        await _notifier.SendAsync(new WorkflowEvent
        {
            Type = "RequestAtStage",
            RequestId = request.Id,
            Stage = request.Stage,
            ContentVersion = request.ContentVersion
        });

        return ToDetails(request);
    }

    /// <summary>
    /// Records a reviewer's decision on the request's CURRENT stage: Approve (moves to the next desk),
    /// SendBack (back to the requester to fix) or Reject (closed). Only the role of that desk may decide,
    /// and never on your own request.
    /// </summary>
    /// <param name="id">The purchase request number.</param>
    /// <remarks>
    /// Callers must send two headers (not shown to AI agents on purpose):
    /// If-Match: the request version they decided on (409 if it changed since),
    /// Idempotency-Key: a unique key; sending the same key again returns the first result and changes nothing.
    /// </remarks>
    [HttpPost("{id:int}/decisions", Name = "DecidePurchaseRequest")]
    public async Task<IActionResult> Decide(int id, DecisionInput input, CancellationToken ct)
    {
        // Observability: a child of the HTTP span (and, through traceparent, of FlowPilot's approval.confirm).
        // Ids, stage, decision TYPE and outcome only: never the reason text or the Idempotency-Key.
        using var activity = ProcurementTelemetry.Source.StartActivity("procurement.decide");

        // The caller's free text never becomes a tag: unknown values would mean unlimited metric series.
        var decisionType = input.Decision is "Approve" or "SendBack" or "Reject" ? input.Decision : "other";
        activity?.SetTag("procurement.request_id", id);
        activity?.SetTag("procurement.decision", decisionType);

        var result = await DecideCoreAsync(id, input, ct);
        var status = (result as Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult)?.StatusCode ?? 200;

        var outcome = status switch
        {
            200 when activity?.GetTagItem("procurement.idempotent_replay") is true => "replayed",
            200 => "applied",
            400 => "invalid",
            403 => "forbidden",
            404 => "not_found",
            409 => "conflict",
            428 => "missing_version",
            _ => "other"
        };

        activity?.SetTag("procurement.outcome", outcome);

        if (status >= 500)
        {
            activity?.SetStatus(ActivityStatusCode.Error, outcome);
        }

        ProcurementTelemetry.Decisions.Add(1,
            new KeyValuePair<string, object?>("procurement.stage", activity?.GetTagItem("procurement.stage") ?? "unknown"),
            new KeyValuePair<string, object?>("procurement.decision", decisionType),
            new KeyValuePair<string, object?>("procurement.outcome", outcome));

        return result;
    }

    private async Task<IActionResult> DecideCoreAsync(int id, DecisionInput input, CancellationToken ct)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].ToString();

        // 1. Same key as an earlier call: it was already applied. Answer the same, change nothing.
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var earlier = await _db.Decisions.AsNoTracking().FirstOrDefaultAsync(d => d.IdempotencyKey == idempotencyKey, ct);

            if (earlier != null && earlier.DecidedById != CurrentUser.Id(User))
            {
                return Conflict(new { error = "This Idempotency-Key was already used by someone else." });
            }

            // Same user, same key, DIFFERENT request: not a retry. Answering "already applied" here would tell the
            // caller that request {id} was decided while nothing happened to it.
            if (earlier != null && earlier.PurchaseRequestId != id)
            {
                return Conflict(new { error = $"This Idempotency-Key was already used for request {earlier.PurchaseRequestId}. Use a new key for a new decision." });
            }

            if (earlier != null)
            {
                // A retry of something already applied: the idempotency key did its job.
                Activity.Current?.SetTag("procurement.idempotent_replay", true);
                return Ok(new { message = "Already applied earlier (same Idempotency-Key). Nothing changed.", requestId = earlier.PurchaseRequestId, decision = earlier.Decision });
            }
        }

        var request = await FindVisibleAsync(id, ct, track: true);

        if (request == null)
        {
            return NotFound(new { error = $"Purchase request {id} was not found, or you may not see it." });
        }

        Activity.Current?.SetTag("procurement.stage", request.Stage);

        // 2. Is anybody allowed to decide at this stage, and is it this user?
        var role = Stages.RoleFor(request.Stage);

        if (role == null)
        {
            return Conflict(new { error = $"Request {id} is at {request.Stage}; there is nothing to decide there." });
        }

        if (!User.IsInRole(role))
        {
            return StatusCode(403, new { error = $"Only a {role} may decide at {request.Stage}." });
        }

        // Separation of duties: nobody approves their own purchase.
        if (request.RequesterId == CurrentUser.Id(User))
        {
            return StatusCode(403, new { error = "You cannot decide on your own request." });
        }

        // 3. The decision must be one of the three, with a reason when it stops the request.
        var decision = Decisions.Normalize(input.Decision);

        if (decision == null)
        {
            return BadRequest(new { error = "Decision must be Approve, SendBack or Reject." });
        }

        if (decision != Decisions.Approve && string.IsNullOrWhiteSpace(input.Reason))
        {
            return BadRequest(new { error = $"A reason is required for {decision}." });
        }

        // 4. Was it decided on the version that is here now?
        var versionProblem = CheckIfMatch(request);

        if (versionProblem != null)
        {
            return versionProblem;
        }

        // 5. Apply it.
        var stageDecided = request.Stage;
        var now = DateTimeOffset.UtcNow;

        _db.Decisions.Add(new DecisionRecord
        {
            PurchaseRequestId = request.Id,
            Stage = stageDecided,
            ContentVersion = request.ContentVersion,
            Decision = decision,
            Reason = input.Reason ?? "",
            DecidedById = CurrentUser.Id(User),
            DecidedByName = CurrentUser.Name(User),
            DecidedAt = now,
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey
        });

        if (decision == Decisions.Approve)
        {
            request.Stage = Stages.NextAfterApprove(stageDecided);
        }
        else if (decision == Decisions.SendBack)
        {
            request.Stage = Stages.Returned;
            request.ReturnedFromStage = stageDecided;
        }
        else
        {
            request.Stage = Stages.Rejected;
        }

        request.Version++;
        request.UpdatedAt = now;

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Someone saved in between (version check) or the same key raced us (unique index).
            return Conflict(new { error = "The request changed while you were deciding. Load it again and retry." });
        }

        await _notifier.SendAsync(new WorkflowEvent
        {
            Type = "DecisionMade",
            RequestId = request.Id,
            Stage = stageDecided,
            ContentVersion = request.ContentVersion
        });

        return Ok(new { message = $"Request {request.Id}: {decision} recorded at {stageDecided}. It is now at {request.Stage}.", requestId = request.Id, decision, newStage = request.Stage, version = request.Version });
    }

    // ---------------- helpers ----------------

    /// <summary>
    /// Writes need "If-Match: &lt;version&gt;". Missing -> 428, different -> 409.
    /// This is how "approve what I looked at, not what it became" is enforced.
    /// </summary>
    private ObjectResult? CheckIfMatch(PurchaseRequest request)
    {
        var header = Request.Headers.IfMatch.ToString().Trim('"', ' ');

        if (string.IsNullOrWhiteSpace(header))
        {
            return StatusCode(428, new { error = "Send the If-Match header with the version you decided on." });
        }

        if (!int.TryParse(header, out var expected) || expected != request.Version)
        {
            return StatusCode(409, new { error = $"Request {request.Id} changed: you saw version {header}, it is now version {request.Version}.", currentVersion = request.Version });
        }

        return null;
    }

    private async Task<PurchaseRequest?> FindVisibleAsync(int id, CancellationToken ct, bool track = false)
    {
        PurchaseRequest? request;

        if (track)
        {
            request = await _db.PurchaseRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
        }
        else
        {
            request = await _db.PurchaseRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        }

        if (request == null)
        {
            return null;
        }

        var decidedByMe = await DecidedByMeAsync(ct);

        // Not allowed to see it = "not found": we do not even confirm that it exists.
        if (!CanSee(request, decidedByMe))
        {
            return null;
        }

        return request;
    }

    private async Task<HashSet<int>> DecidedByMeAsync(CancellationToken ct)
    {
        var me = CurrentUser.Id(User);
        var ids = await _db.Decisions.AsNoTracking().Where(d => d.DecidedById == me).Select(d => d.PurchaseRequestId).ToListAsync(ct);

        return new HashSet<int>(ids);
    }

    private bool CanSee(PurchaseRequest request, HashSet<int> decidedByMe)
    {
        if (User.IsInRole(Roles.Manager) || User.IsInRole(Roles.Auditor))
        {
            return true;
        }

        if (request.RequesterId == CurrentUser.Id(User))
        {
            return true;
        }

        if (decidedByMe.Contains(request.Id))
        {
            return true;
        }

        // A reviewer sees what waits at their own desk.
        var role = Stages.RoleFor(request.Stage);

        return role != null && User.IsInRole(role);
    }

    private static void CopyInput(PurchaseRequestInput input, PurchaseRequest request)
    {
        request.Title = input.Title.Trim();
        request.Justification = input.Justification.Trim();
        request.Department = input.Department.Trim();
        request.Category = input.Category.Trim();
        request.Vendor = input.Vendor.Trim();
        request.Quantity = input.Quantity;
        request.UnitPrice = input.UnitPrice;
        request.HasQuotation = input.HasQuotation;
    }

    private static PurchaseRequestDetails ToDetails(PurchaseRequest request)
    {
        return new PurchaseRequestDetails
        {
            Id = request.Id,
            Title = request.Title,
            Justification = request.Justification,
            Department = request.Department,
            Category = request.Category,
            Vendor = request.Vendor,
            Quantity = request.Quantity,
            UnitPrice = request.UnitPrice,
            Total = request.Total,
            HasQuotation = request.HasQuotation,
            RequesterId = request.RequesterId,
            RequesterName = request.RequesterName,
            Stage = request.Stage,
            ReturnedFromStage = request.ReturnedFromStage,
            Version = request.Version,
            ContentVersion = request.ContentVersion,
            CreatedAt = request.CreatedAt,
            UpdatedAt = request.UpdatedAt
        };
    }
}
