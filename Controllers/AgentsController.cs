using System.ComponentModel.DataAnnotations;
using DocumentRAG.Services.Agents;
using DocumentRAG.Services.Mcp;
using Microsoft.AspNetCore.Mvc;

namespace DocumentRAG.Controllers;

public record AgentQuestion([Required, StringLength(1000)] string Question);

public record AgentSessionQuestion([Required, StringLength(1000)] string Question, [StringLength(64)] string? SessionId);

public record AgentChatMessage([Required, StringLength(64)] string UserId, [Required, StringLength(1000)] string Message);

public record AgentGoal([Required, StringLength(1000)] string Goal);

public record ApprovalDecision([Required] bool? Approve);

/// <summary>One chat message for the router. Mode "auto" lets the router choose; any agent name forces that agent.</summary>
public record AskRequest(
    [Required, StringLength(1000)] string Message,
    [Required, StringLength(64)] string SessionId,
    [StringLength(64)] string? UserId,
    [StringLength(20)] string? Mode);

/// <summary>
/// Stage 7: AI agents. One endpoint per topic, so each technique can be tried on its own.
/// Demo only: there is no login, so userId is not verified.
/// </summary>
[Route("agents")]
[ApiController]
[LlmFailureFilter]
public class AgentsController : ControllerBase
{
    // ---------------- 7.1 to 7.4 ----------------

    [HttpPost("simple")]
    public async Task<ActionResult<AgentResult>> Simple(AgentQuestion request, [FromServices] SimpleAgent agent, CancellationToken ct)
    {
        return await Run(() => agent.RunAsync(request.Question, ct), ct);
    }

    [HttpPost("react")]
    public async Task<ActionResult<AgentResult>> ReAct(AgentQuestion request, [FromServices] ReActAgent agent, CancellationToken ct)
    {
        return await Run(() => agent.RunAsync(request.Question, ct), ct);
    }

    [HttpPost("plan")]
    public async Task<ActionResult<AgentResult>> Plan(AgentQuestion request, [FromServices] PlanningAgent agent, CancellationToken ct)
    {
        return await Run(() => agent.RunAsync(request.Question, ct), ct);
    }

    [HttpPost("tools")]
    public async Task<ActionResult<AgentResult>> Tools(AgentQuestion request, [FromServices] ToolCallingAgent agent, CancellationToken ct)
    {
        return await Run(() => agent.RunAsync(request.Question, ct), ct);
    }

    // ---------------- Approvals (human in the loop) ----------------

    [HttpGet("approvals")]
    public IActionResult Approvals([FromServices] ApprovalStore store)
    {
        return Ok(new { store.Pending, store.Decided });
    }

    [HttpPost("approvals/{id}")]
    public IActionResult Decide(
        string id,
        ApprovalDecision decision,
        [FromServices] ApprovalStore store,
        [FromServices] FileMoveStore fileMoves)
    {
        var decided = store.Decide(id, decision.Approve!.Value);

        if (decided == null)
        {
            return NotFound("Unknown or already decided.");
        }

        // 7.10: a file move the agent planned happens HERE, only after a person said yes.
        string? outcome = null;

        if (decided.Approved)
        {
            outcome = fileMoves.Execute(id);
        }
        else
        {
            fileMoves.Forget(id);
        }

        return Ok(new { decided.Action, decided.Approved, decided.DecidedAt, Outcome = outcome });
    }

    // ---------------- 7.5 Memory ----------------

    [HttpPost("chat")]
    public async Task<ActionResult<AgentResult>> Chat(AgentChatMessage request, [FromServices] MemoryAgent agent, CancellationToken ct)
    {
        return await Run(() => agent.ChatAsync(request.UserId, request.Message, ct), ct);
    }

    [HttpGet("memory/{userId}")]
    public async Task<IActionResult> Memory(string userId, [FromServices] AgentMemoryStore store, CancellationToken ct)
    {
        var facts = await store.FactsAsync(userId, ct);

        // Return the text and date only; the embedding vectors are not useful to read.
        var result = new List<object>();

        foreach (var fact in facts)
        {
            result.Add(new { fact.Text, fact.SavedAt });
        }

        return Ok(result);
    }

    [HttpDelete("memory/{userId}")]
    public async Task<IActionResult> Forget(string userId, [FromServices] AgentMemoryStore store, CancellationToken ct)
    {
        await store.ForgetAsync(userId, ct);
        return NoContent();
    }

    // ---------------- 7.6 Autonomous workflow ----------------

    [HttpPost("autonomous")]
    public IActionResult StartRun(AgentGoal request, [FromServices] WorkflowStore store)
    {
        var run = store.Start(request.Goal);

        if (run == null)
        {
            return StatusCode(429, "Too many runs are waiting. Try again later.");
        }

        // 202 Accepted: the work continues in the background.
        return Accepted($"/agents/autonomous/{run.Id}", run);
    }

    [HttpGet("autonomous/{id}")]
    public IActionResult GetRun(string id, [FromServices] WorkflowStore store)
    {
        var run = store.Get(id);

        if (run == null)
        {
            return NotFound();
        }

        return Ok(run);
    }

    [HttpDelete("autonomous/{id}")]
    public IActionResult CancelRun(string id, [FromServices] WorkflowStore store)
    {
        if (!store.Cancel(id))
        {
            return NotFound("Unknown or already finished.");
        }

        return Accepted();
    }

    // ---------------- 7.7 to 7.9 ----------------

    [HttpPost("rag")]
    public async Task<ActionResult<AgentResult>> Rag(AgentQuestion request, [FromServices] AgenticRagAgent agent, CancellationToken ct)
    {
        return await Run(() => agent.RunAsync(request.Question, ct), ct);
    }

    [HttpPost("team")]
    public async Task<ActionResult<AgentResult>> Team(AgentQuestion request, [FromServices] MultiAgentTeam team, CancellationToken ct)
    {
        return await Run(() => team.RunAsync(request.Question, ct), ct);
    }

    [HttpPost("framework")]
    public async Task<ActionResult<AgentResult>> Framework(AgentSessionQuestion request, [FromServices] AgentFrameworkService service, CancellationToken ct)
    {
        return await Run(() => service.AskAsync(request.Question, request.SessionId, ct), ct);
    }

    [HttpPost("framework/workflow")]
    public async Task<ActionResult<AgentResult>> FrameworkWorkflow(AgentQuestion request, [FromServices] AgentFrameworkService service, CancellationToken ct)
    {
        return await Run(() => service.WorkflowAsync(request.Question, ct), ct);
    }

    // ---------------- 7.10 File assistant ----------------

    /// <summary>Count, find, summarise and PROPOSE moves in the allowed folders (moves need approval).</summary>
    [HttpPost("files")]
    public async Task<ActionResult<AgentResult>> Files(AgentQuestion request, [FromServices] FileAgent agent, CancellationToken ct)
    {
        return await Run(() => agent.RunAsync(request.Question, ct), ct);
    }

    // ---------------- 8 MCP client: tools from external MCP servers ----------------

    /// <summary>Every configured MCP server: connected or not, its tools, and which ones the agent may use.</summary>
    [HttpGet("mcp/servers")]
    public async Task<IActionResult> McpServers([FromServices] McpClientHub hub, CancellationToken ct)
    {
        return Ok(await hub.StatusAsync(ct));
    }

    /// <summary>An agent with our own tools plus the allowed tools of every connected MCP server.</summary>
    [HttpPost("mcp")]
    public async Task<ActionResult<AgentResult>> Mcp(AgentQuestion request, [FromServices] McpAgent agent, CancellationToken ct)
    {
        return await Run(() => agent.RunAsync(request.Question, ct), ct);
    }

    // ---------------- The front door: one endpoint for every question ----------------

    /// <summary>Every agent the router can choose, with when to use it.</summary>
    [HttpGet("routes")]
    public IActionResult Routes()
    {
        return Ok(ChatRouter.Catalog);
    }

    /// <summary>Which agent WOULD answer? Rules only: no LLM, instant (the UI calls it while you type).</summary>
    [HttpPost("route")]
    public IActionResult Route(AgentQuestion request)
    {
        return Ok(ChatRouter.Decide(request.Question));
    }

    /// <summary>The router decides which agent answers, explains why, and runs it.</summary>
    [HttpPost("ask")]
    public async Task<ActionResult<RoutedReply>> Ask(
        AskRequest request,
        [FromServices] ChatRouter router,
        [FromServices] IWebHostEnvironment environment,
        CancellationToken ct)
    {
        var mode = request.Mode ?? ChatRouter.Auto;

        // Choosing an agent by hand is a developer tool. Hiding the dropdown in the employee's
        // window is not enough (anyone can send "mode" themselves), so the server checks too.
        if (mode != ChatRouter.Auto && !environment.IsDevelopment())
        {
            return StatusCode(403, "Only the router may choose an agent.");
        }

        var known = mode == ChatRouter.Auto;

        foreach (var route in ChatRouter.Catalog)
        {
            if (route.Agent == mode)
            {
                known = true;
            }
        }

        if (!known)
        {
            return BadRequest($"Unknown mode '{mode}'.");
        }

        var userId = request.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            userId = "demo-user";
        }

        try
        {
            return Ok(await router.AskAsync(request.Message, request.SessionId, userId, mode, ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499);
        }
        catch (AgentBudgetExceededException ex)
        {
            return StatusCode(422, ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message.StartsWith("Too many background runs", StringComparison.Ordinal))
        {
            return StatusCode(429, ex.Message);
        }
    }

    /// <summary>Runs an agent and turns the expected problems into HTTP status codes.</summary>
    private async Task<ActionResult<AgentResult>> Run(Func<Task<AgentResult>> agentCall, CancellationToken ct)
    {
        try
        {
            var result = await agentCall();
            return Ok(result);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499); // the client stopped waiting
        }
        catch (AgentBudgetExceededException ex)
        {
            return StatusCode(422, ex.Message);
        }
    }
}
