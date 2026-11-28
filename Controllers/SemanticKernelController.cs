using DocumentRAG.Services.SemanticKernel;
using Microsoft.AspNetCore.Mvc;

namespace DocumentRAG.Controllers;

public record SkQuestionRequest(string Question, string? Invocation = "auto");

/// <summary>
/// Section 6 — Semantic Kernel endpoints over the same documents, retrieval pipeline
/// and Qdrant collection as /documents/search.
/// </summary>
[Route("sk")]
[ApiController]
public class SemanticKernelController : ControllerBase
{
    private readonly SemanticKernelRagService _service;

    public SemanticKernelController(SemanticKernelRagService service)
    {
        _service = service;
    }

    /// <summary>6.1/6.2: what the kernel knows — every plugin, function, description and parameter.</summary>
    [HttpGet("plugins")]
    public IActionResult Plugins() => Ok(
        _service.Kernel.Plugins.Select(plugin => new
        {
            plugin.Name,
            Functions = plugin.Select(f => new
            {
                f.Name,
                f.Description,
                Parameters = f.Metadata.Parameters.Select(p => new { p.Name, p.Description, p.IsRequired, Type = p.ParameterType?.Name })
            })
        }));

    /// <summary>6.4: the LLM decides when to call search_documents. Invocation: "auto" (SK runs tools) or "manual" (our loop runs them).</summary>
    [HttpPost("ask")]
    public async Task<IActionResult> Ask([FromBody] SkQuestionRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Question))
            return BadRequest("Please provide a question.");

        var invocation = request.Invocation?.Trim().ToLowerInvariant() ?? "auto";

        if (invocation is not ("auto" or "manual"))
            return BadRequest("Invocation must be 'auto' or 'manual'.");

        return Ok(await _service.AskAsync(request.Question, autoInvoke: invocation == "auto", cancellationToken));
    }

    /// <summary>6.2 + 6.3: explicit pipeline — search_documents (native) then AnswerWithCitations (prompt).</summary>
    [HttpPost("answer")]
    public async Task<IActionResult> Answer([FromBody] SkQuestionRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Question))
            return BadRequest("Please provide a question.");

        return Ok(await _service.AnswerWithPipelineAsync(request.Question, cancellationToken));
    }

    /// <summary>6.3: prompt function with structured JSON output.</summary>
    [HttpPost("classify")]
    public async Task<IActionResult> Classify([FromBody] SkQuestionRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Question))
            return BadRequest("Please provide a question.");

        var (classification, raw) = await _service.ClassifyAsync(request.Question, cancellationToken);

        return Ok(new { request.Question, Classification = classification, Parsed = classification != null, Raw = raw });
    }
}
