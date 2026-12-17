namespace ProcurementDemo.Workflow;

/// <summary>
/// The desks a request passes:
///   ProcurementReview -> FinanceReview -> ManagerApproval -> Approved
/// SendBack at any desk -> Returned (the requester fixes it and resubmits to the same desk).
/// Reject at any desk  -> Rejected (closed).
/// </summary>
public static class Stages
{
    public const string ProcurementReview = "ProcurementReview";
    public const string FinanceReview = "FinanceReview";
    public const string ManagerApproval = "ManagerApproval";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Returned = "Returned";

    /// <summary>The role that may decide at a stage, or null when nobody decides there.</summary>
    public static string? RoleFor(string stage)
    {
        if (stage == ProcurementReview)
        {
            return Roles.ProcurementReviewer;
        }

        if (stage == FinanceReview)
        {
            return Roles.FinanceReviewer;
        }

        if (stage == ManagerApproval)
        {
            return Roles.Manager;
        }

        return null;
    }

    /// <summary>Where an approved request goes next.</summary>
    public static string NextAfterApprove(string stage)
    {
        if (stage == ProcurementReview)
        {
            return FinanceReview;
        }

        if (stage == FinanceReview)
        {
            return ManagerApproval;
        }

        return Approved;
    }
}

public static class Roles
{
    public const string Requester = "requester";
    public const string ProcurementReviewer = "procurement-reviewer";
    public const string FinanceReviewer = "finance-reviewer";
    public const string Manager = "manager";

    /// <summary>Read-only access to everything. Used by FlowPilot's shadow mode, which must never change data.</summary>
    public const string Auditor = "auditor";
}

public static class Decisions
{
    public const string Approve = "Approve";
    public const string SendBack = "SendBack";
    public const string Reject = "Reject";

    /// <summary>"approve", "send back", "SEND_BACK" -> the exact value, or null when it is not one of the three.</summary>
    public static string? Normalize(string? value)
    {
        if (value == null)
        {
            return null;
        }

        var compact = value.Replace(" ", "").Replace("_", "").Replace("-", "");

        if (compact.Equals(Approve, StringComparison.OrdinalIgnoreCase))
        {
            return Approve;
        }

        if (compact.Equals(SendBack, StringComparison.OrdinalIgnoreCase))
        {
            return SendBack;
        }

        if (compact.Equals(Reject, StringComparison.OrdinalIgnoreCase))
        {
            return Reject;
        }

        return null;
    }
}
