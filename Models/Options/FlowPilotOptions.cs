namespace DocumentRAG.Models.Options;

/// <summary>FlowPilot-lite: how the agents reach the Procurement app, and what they may do there.</summary>
public class FlowPilotOptions
{
    public const string SectionName = "FlowPilot";

    public string ConnectionString { get; set; } = "Data Source=App_Data/flowpilot.db";

    /// <summary>The Procurement app (a separate program). Its Swagger is at {base}swagger/v1/swagger.json.</summary>
    public string ProcurementBaseUrl { get; set; } = "https://localhost:7245/";

    /// <summary>
    /// The ONLY operations the agent gets as tools (an allow-list). Everything else in the Swagger is ignored,
    /// e.g. CreatePurchaseRequest and ResubmitPurchaseRequest: the agent may not create or edit requests.
    /// </summary>
    public List<string> AllowedOperations { get; set; } = new List<string>();

    /// <summary>Allowed operations that CHANGE data. The agent can only propose them; a person confirms.</summary>
    public List<string> WriteOperations { get; set; } = new List<string>();

    /// <summary>Shared secret the Procurement app sends with its webhook events (X-FlowPilot-Key).</summary>
    public string EventsKey { get; set; } = "";

    /// <summary>Development only: accept the ASP.NET dev certificate on localhost even if this PC does not trust it.</summary>
    public bool AcceptLocalDevCertificate { get; set; }

    /// <summary>How long a prepared action may wait for confirmation.</summary>
    public int ProposalMinutes { get; set; } = 15;

    /// <summary>Development only: create the fictional demo users (asha, ravi, priya, kiran, meena, admin).</summary>
    public bool SeedDemoUsers { get; set; }
    public string DemoPassword { get; set; } = "";

    public ShadowOptions Shadow { get; set; } = new ShadowOptions();
}

/// <summary>Shadow mode: the AI reviews a desk silently; we compare with the human's decision.</summary>
public class ShadowOptions
{
    public bool Enabled { get; set; } = true;

    /// <summary>The desk the AI shadows.</summary>
    public string Stage { get; set; } = "ProcurementReview";

    /// <summary>Change this whenever the checks or the prompt change, so results of different versions are never mixed.</summary>
    public string PromptVersion { get; set; } = "procurement-review-v1";

    // ---- The desk's checklist (plain C# checks, no AI) ----
    public decimal QuotationRequiredAbove { get; set; } = 50000;
    public int MinJustificationLength { get; set; } = 30;
    public List<string> ApprovedVendors { get; set; } = new List<string>();

    /// <summary>Text that tries to instruct the reviewer. Never sent to the model; a human must look.</summary>
    public List<string> SuspiciousPhrases { get; set; } = new List<string>();
}
