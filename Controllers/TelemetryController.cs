using DocumentRAG.Services.Observability;
using Microsoft.AspNetCore.Mvc;

namespace DocumentRAG.Controllers;

/// <summary>
/// Stage 9: a no-install trace viewer over the last traces kept in memory. Development only:
/// on a real system this is the job of Jaeger, Grafana Tempo, Aspire Dashboard, Azure Monitor...
/// (See docs/Observability-Guide.md.)
/// </summary>
[ApiController]
[Route("telemetry")]
public class TelemetryController : ControllerBase
{
    private readonly InMemoryTelemetryStore? _store;
    private readonly IWebHostEnvironment _environment;

    public TelemetryController(IWebHostEnvironment environment, InMemoryTelemetryStore? store = null)
    {
        _environment = environment;
        _store = store;
    }

    /// <summary>Recent traces, newest first: root span, duration, span count, errors, slowest child.</summary>
    [HttpGet("traces")]
    public IActionResult Traces([FromQuery] int limit = 50)
    {
        return Guarded(store => Ok(store.Traces(limit)));
    }

    /// <summary>One trace: every span (with attributes and events) and the log lines written inside it.</summary>
    [HttpGet("traces/{traceId}")]
    public IActionResult Trace(string traceId)
    {
        return Guarded(store =>
        {
            var trace = store.Trace(traceId);
            return trace == null ? NotFound() : Ok(new { traceId, spans = trace.Value.Spans, logs = trace.Value.Logs });
        });
    }

    /// <summary>One trace as a text waterfall: the quickest way to SEE where the time went.</summary>
    [HttpGet("traces/{traceId}/tree")]
    public IActionResult Tree(string traceId)
    {
        return Guarded(store =>
        {
            var trace = store.Trace(traceId);
            return trace == null ? NotFound() : Content(InMemoryTelemetryStore.RenderTree(trace.Value.Spans), "text/plain; charset=utf-8");
        });
    }

    /// <summary>Slowest spans. name=chat: LLM calls; name=tool: tool calls; name=agent.run: whole agent runs.</summary>
    [HttpGet("slow")]
    public IActionResult Slow([FromQuery] string? name = null, [FromQuery] int top = 10)
    {
        return Guarded(store => Ok(store.Slowest(name, top)));
    }

    /// <summary>Failed spans, newest first, each with its trace id.</summary>
    [HttpGet("errors")]
    public IActionResult Errors([FromQuery] int top = 20)
    {
        return Guarded(store => Ok(store.Errors(top)));
    }

    /// <summary>The latest metric values (refreshed every 5 seconds).</summary>
    [HttpGet("metrics")]
    public IActionResult Metrics()
    {
        return Guarded(store => Ok(store.Metrics()));
    }

    [HttpDelete]
    public IActionResult Clear()
    {
        return Guarded(store =>
        {
            store.Clear();
            return NoContent();
        });
    }

    private IActionResult Guarded(Func<InMemoryTelemetryStore, IActionResult> action)
    {
        // Traces show which users asked what agent when: never expose this outside Development.
        if (!_environment.IsDevelopment() || _store == null)
        {
            return NotFound();
        }

        return action(_store);
    }
}
