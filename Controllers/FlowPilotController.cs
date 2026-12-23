using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Agents;
using DocumentRAG.Services.FlowPilot;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Controllers;

public record FlowPilotQuestion([Required, StringLength(1000)] string Question);

/// <summary>An event from the Procurement app's webhook.</summary>
public record ProcurementEvent(string Type, int RequestId, string Stage, int ContentVersion);

/// <summary>
/// FlowPilot-lite. Everything here needs a signed-in user, except the webhook, which needs the shared key.
/// </summary>
[ApiController]
[Route("flowpilot")]
[Authorize]
[LlmFailureFilter]
public class FlowPilotController : ControllerBase
{
    // ---------------- Steps 3-5: the assistant ----------------

    /// <summary>Ask about purchase requests, or ask to approve / send back / reject one (it is only prepared).</summary>
    [HttpPost("ask")]
    public async Task<ActionResult<AgentResult>> Ask(FlowPilotQuestion request, [FromServices] ProcurementAgent agent, CancellationToken ct)
    {
        return await agent.RunAsync(request.Question, CurrentUser(), ct);
    }

    /// <summary>My prepared actions, newest first.</summary>
    [HttpGet("proposals")]
    public async Task<ActionResult<List<ActionProposal>>> Proposals([FromServices] ProposalService proposals, CancellationToken ct)
    {
        return await proposals.ListForUserAsync(CurrentUser().Id, ct);
    }

    [HttpPost("proposals/{id}/confirm")]
    public async Task<ActionResult<ActionProposal>> Confirm(string id, [FromServices] ProposalService proposals, CancellationToken ct)
    {
        var user = CurrentUser();
        var proposal = await proposals.ConfirmAsync(id, user.Id, user.Token, ct);

        if (proposal == null)
        {
            return NotFound(new { error = "No such proposal for you." });
        }

        return proposal;
    }

    [HttpPost("proposals/{id}/cancel")]
    public async Task<ActionResult<ActionProposal>> Cancel(string id, [FromServices] ProposalService proposals, CancellationToken ct)
    {
        var proposal = await proposals.CancelAsync(id, CurrentUser().Id, ct);

        if (proposal == null)
        {
            return NotFound(new { error = "No such proposal for you." });
        }

        return proposal;
    }

    /// <summary>Developer view: what the Swagger file offers, and what the agent is allowed to use.</summary>
    [HttpGet("tools")]
    [Authorize(Roles = "developer,admin")]
    public async Task<ActionResult<List<DiscoveredOperation>>> Tools([FromServices] ProcurementSpec spec, CancellationToken ct)
    {
        try
        {
            return await spec.DiscoverAsync(ct);
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(503, new { error = ex.Message });
        }
    }

    // ---------------- Step 6: shadow mode ----------------

    /// <summary>
    /// Webhook from the Procurement app. Answers at once; the AI looks later in the background.
    /// No user here, so the caller proves itself with the shared key.
    /// </summary>
    [HttpPost("events")]
    [AllowAnonymous]
    public IActionResult Event(ProcurementEvent workflowEvent, [FromServices] ShadowQueue queue, [FromServices] IOptions<FlowPilotOptions> options)
    {
        var sent = Request.Headers["X-FlowPilot-Key"].ToString();

        if (!SameSecret(sent, options.Value.EventsKey))
        {
            return Unauthorized();
        }

        if (workflowEvent.Stage == options.Value.Shadow.Stage)
        {
            queue.Enqueue(workflowEvent.RequestId);
        }

        return Accepted();
    }

    /// <summary>Look at every request again (e.g. the first time, for the demo data). Runs in the background.</summary>
    [HttpPost("shadow/sync")]
    [Authorize(Roles = "developer,admin")]
    public async Task<IActionResult> SyncAll([FromServices] ShadowService shadow, [FromServices] ShadowQueue queue, CancellationToken ct)
    {
        try
        {
            var count = await shadow.QueueAllAsync(queue, ct);
            return Accepted(new { queued = count, message = "The AI reviews them in the background; refresh the dashboard in a minute." });
        }
        catch (HttpRequestException ex)
        {
            return StatusCode(503, new { error = $"The Procurement app is not reachable: {ex.Message}" });
        }
    }

    /// <summary>Step 7: the numbers. One row per prompt version.</summary>
    [HttpGet("shadow/summary")]
    [Authorize(Roles = "developer,admin,manager")]
    public async Task<ActionResult<List<ShadowSummary>>> Summary([FromServices] ShadowService shadow, CancellationToken ct)
    {
        return await shadow.SummaryAsync(ct);
    }

    /// <summary>Step 7: every AI evaluation next to the human decision, to investigate disagreements.</summary>
    [HttpGet("shadow/evaluations")]
    [Authorize(Roles = "developer,admin,manager")]
    public async Task<ActionResult<List<ShadowEvaluation>>> Evaluations([FromServices] ShadowService shadow, CancellationToken ct)
    {
        return await shadow.ListAsync(ct);
    }

    // ---------------- helpers ----------------

    private FlowPilotUser CurrentUser()
    {
        var roles = new List<string>();

        foreach (var claim in User.FindAll("role"))
        {
            roles.Add(claim.Value);
        }

        // The raw token the user sent us: the agent forwards exactly this to the Procurement app.
        var header = Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header.Substring(7).Trim() : "";

        return new FlowPilotUser
        {
            Id = User.FindFirst("sub")?.Value ?? "",
            DisplayName = User.FindFirst("name")?.Value ?? "",
            Roles = roles,
            Token = token
        };
    }

    /// <summary>Compares in constant time, so the answer time does not reveal how much of the key was right.</summary>
    private static bool SameSecret(string sent, string expected)
    {
        if (string.IsNullOrEmpty(sent) || string.IsNullOrEmpty(expected))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent), Encoding.UTF8.GetBytes(expected));
    }
}
