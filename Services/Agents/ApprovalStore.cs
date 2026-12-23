using System.Collections.Concurrent;
using DocumentRAG.Services.Observability;

namespace DocumentRAG.Services.Agents;

public record PendingAction(string Id, string Type, string Details, DateTimeOffset CreatedAt);

public record DecidedAction(PendingAction Action, bool Approved, DateTimeOffset DecidedAt);

/// <summary>
/// Human in the loop. An agent can only PROPOSE an action; a person decides.
/// There is deliberately no tool that approves. (Kept in memory: lost on restart.)
/// </summary>
public class ApprovalStore
{
    private readonly ConcurrentDictionary<string, PendingAction> _pending = new ConcurrentDictionary<string, PendingAction>();
    private readonly ConcurrentQueue<DecidedAction> _decided = new ConcurrentQueue<DecidedAction>();

    /// <summary>Waiting actions, oldest first.</summary>
    public IEnumerable<PendingAction> Pending
    {
        get
        {
            var list = new List<PendingAction>(_pending.Values);
            list.Sort((a, b) => a.CreatedAt.CompareTo(b.CreatedAt));
            return list;
        }
    }

    public IEnumerable<DecidedAction> Decided
    {
        get { return _decided; }
    }

    public PendingAction Propose(string type, string details)
    {
        var id = Guid.NewGuid().ToString("N").Substring(0, 8);
        var action = new PendingAction(id, type, details, DateTimeOffset.UtcNow);

        _pending[action.Id] = action;

        // Stage 9: the type ("leave", "file-move"...) and id only; the details text can be personal.
        using var activity = Telemetry.StartApproval("propose", id);
        activity?.SetTag("approval.type", type);
        Telemetry.EndApproval(activity, "propose", "Pending");

        return action;
    }

    /// <summary>Returns null when the id is unknown or already decided.</summary>
    public DecidedAction? Decide(string id, bool approve)
    {
        using var activity = Telemetry.StartApproval("decide", id);

        // TryRemove succeeds only once, so a double click cannot approve twice.
        if (!_pending.TryRemove(id, out var action))
        {
            Telemetry.EndApproval(activity, "decide", "NotFound");
            return null;
        }

        activity?.SetTag("approval.type", action.Type);

        // Demo: a real system would call the HR / IT system here when approved.
        var decided = new DecidedAction(action, approve, DateTimeOffset.UtcNow);
        _decided.Enqueue(decided);

        Telemetry.EndApproval(activity, "decide", approve ? "Approved" : "Rejected");
        return decided;
    }
}
