namespace ProcurementDemo.Models;

/// <summary>One purchase request. This app is the source of truth for it; FlowPilot only reads it through the API.</summary>
public class PurchaseRequest
{
    public int Id { get; set; }

    // ---- What the requester filled in (the "content") ----
    public string Title { get; set; } = "";
    public string Justification { get; set; } = "";
    public string Department { get; set; } = "";
    public string Category { get; set; } = "";
    public string Vendor { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public bool HasQuotation { get; set; }

    // ---- Who and where ----
    public string RequesterId { get; set; } = "";
    public string RequesterName { get; set; } = "";

    /// <summary>One of the values in <see cref="Workflow.Stages"/>.</summary>
    public string Stage { get; set; } = "";

    /// <summary>When the request is Returned: the stage that sent it back (it goes back there on resubmit).</summary>
    public string? ReturnedFromStage { get; set; }

    /// <summary>
    /// Goes up on EVERY change (content, stage). A decision must name the version it was made on
    /// (If-Match header), so nobody approves a request that changed after they looked at it.
    /// </summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// Goes up only when the requester changes the CONTENT (resubmit). Shadow mode compares the AI and
    /// the human on the same content version, so both judged exactly the same information.
    /// </summary>
    public int ContentVersion { get; set; } = 1;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public decimal Total
    {
        get { return Quantity * UnitPrice; }
    }
}

/// <summary>One decision a person made on a request, at one stage. Never changed after it is written.</summary>
public class DecisionRecord
{
    public int Id { get; set; }
    public int PurchaseRequestId { get; set; }
    public string Stage { get; set; } = "";
    public int ContentVersion { get; set; }

    /// <summary>Approve, SendBack or Reject.</summary>
    public string Decision { get; set; } = "";
    public string Reason { get; set; } = "";

    public string DecidedById { get; set; } = "";
    public string DecidedByName { get; set; } = "";
    public DateTimeOffset DecidedAt { get; set; }

    /// <summary>
    /// Sent by the caller (Idempotency-Key header). The same key twice = the same decision, applied once.
    /// This is what makes a double click on "Confirm" harmless.
    /// </summary>
    public string? IdempotencyKey { get; set; }
}
