using DocumentRAG.Models.Evaluation;
using DocumentRAG.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace DocumentRAG.Controllers;

[Route("[controller]")]
[ApiController]
public class EvaluationController : ControllerBase
{
    private readonly IEvaluationService _evaluationService;

    public EvaluationController(IEvaluationService evaluationService)
    {
        _evaluationService = evaluationService;
    }

    /// <summary>Evaluate one reranking mode (RerankingMode: Baseline | LLM | CrossEncoder).</summary>
    [HttpPost("run")]
    public async Task<IActionResult> RunEvaluation(
        [FromBody] EvaluationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _evaluationService.EvaluateAsync(request, cancellationToken));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// Check the dataset against the index: every evidence quote must appear in an
    /// indexed chunk, and every referenced document must be uploaded.
    /// </summary>
    [HttpGet("dataset/validate")]
    public async Task<IActionResult> ValidateDataset(CancellationToken cancellationToken)
        => Ok(await _evaluationService.ValidateDatasetAsync(cancellationToken));

    /// <summary>
    /// Compare Baseline vs LLM (Gemma) vs Cross-Encoder on identical candidate sets.
    /// Set RetrievalOnly=true for a fast retrieval benchmark without LLM judges.
    /// </summary>
    [HttpPost("compare")]
    public async Task<IActionResult> Compare(
        [FromBody] EvaluationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _evaluationService.CompareAsync(request, cancellationToken));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }
}
