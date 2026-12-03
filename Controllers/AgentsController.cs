using System.ComponentModel.DataAnnotations;
using DocumentRAG.Services.Agents;
using Microsoft.AspNetCore.Mvc;

namespace DocumentRAG.Controllers;

public record AgentQuestion([Required, StringLength(1000)] string Question);

public record AgentSessionQuestion([Required, StringLength(1000)] string Question, [StringLength(64)] string? SessionId);

public record AgentChatMessage([Required, StringLength(64)] string UserId, [Required, StringLength(1000)] string Message);

public record AgentGoal([Required, StringLength(1000)] string Goal);

public record ApprovalDecision([Required] bool? Approve);

/// <summary>
/// Stage 7: AI agents. One endpoint per topic, so each technique can be tried on its own.
/// Demo only: there is no login, so userId is not verified.
/// </summary>
[Route("agents")]
[ApiController]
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
    public IActionResult Decide(string id, ApprovalDecision decision, [FromServices] ApprovalStore store)
    {
        var decided = store.Decide(id, decision.Approve!.Value);

        if (decided == null)
        {
            return NotFound("Unknown or already decided.");
        }

        return Ok(decided);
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
