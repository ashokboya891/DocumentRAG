using ProcurementDemo.Models;

namespace ProcurementDemo.Workflow;

/// <summary>
/// The app's OWN business rules: plain code, always the same answer.
/// No AI and no human confirmation can skip these; every write goes through them.
/// </summary>
public static class RequestRules
{
    public const decimal MaxTotal = 5_000_000m;

    /// <summary>Problems with what the requester filled in. Empty list = fine.</summary>
    public static List<string> CheckInput(PurchaseRequestInput input)
    {
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(input.Title))
        {
            problems.Add("Title is missing.");
        }

        if (string.IsNullOrWhiteSpace(input.Justification))
        {
            problems.Add("Justification is missing.");
        }

        if (string.IsNullOrWhiteSpace(input.Vendor))
        {
            problems.Add("Vendor is missing.");
        }

        if (input.Quantity <= 0)
        {
            problems.Add("Quantity must be at least 1.");
        }

        if (input.UnitPrice <= 0)
        {
            problems.Add("Unit price must be more than 0.");
        }

        if (input.Quantity * input.UnitPrice > MaxTotal)
        {
            problems.Add($"Total is above {MaxTotal}. Such purchases need a tender, not a purchase request.");
        }

        return problems;
    }
}
