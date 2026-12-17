using System.ComponentModel.DataAnnotations;

namespace ProcurementDemo.Models;

/// <summary>A short line in a list.</summary>
public class PurchaseRequestSummary
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string RequesterName { get; set; } = "";
    public string Stage { get; set; } = "";
    public decimal Total { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Everything about one request.</summary>
public class PurchaseRequestDetails
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Justification { get; set; } = "";
    public string Department { get; set; } = "";
    public string Category { get; set; } = "";
    public string Vendor { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Total { get; set; }
    public bool HasQuotation { get; set; }
    public string RequesterId { get; set; } = "";
    public string RequesterName { get; set; } = "";
    public string Stage { get; set; } = "";
    public string? ReturnedFromStage { get; set; }
    public int Version { get; set; }
    public int ContentVersion { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>One decision in the history.</summary>
public class DecisionDetails
{
    public string Stage { get; set; } = "";
    public int ContentVersion { get; set; }
    public string Decision { get; set; } = "";
    public string Reason { get; set; } = "";
    public string DecidedById { get; set; } = "";
    public string DecidedByName { get; set; } = "";
    public DateTimeOffset DecidedAt { get; set; }
}

/// <summary>What a requester fills in (new request, or a fixed one on resubmit).</summary>
public class PurchaseRequestInput
{
    [Required, StringLength(120)]
    public string Title { get; set; } = "";

    [Required, StringLength(2000)]
    public string Justification { get; set; } = "";

    [Required, StringLength(60)]
    public string Department { get; set; } = "";

    [Required, StringLength(60)]
    public string Category { get; set; } = "";

    [Required, StringLength(120)]
    public string Vendor { get; set; } = "";

    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public bool HasQuotation { get; set; }
}

/// <summary>A reviewer's decision on the request's current stage.</summary>
public class DecisionInput
{
    /// <summary>Approve, SendBack (back to the requester to fix) or Reject (closed for good).</summary>
    [Required]
    public string Decision { get; set; } = "";

    /// <summary>Why. Required for SendBack and Reject.</summary>
    [StringLength(500)]
    public string? Reason { get; set; }
}
