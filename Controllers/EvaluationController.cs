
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

    [HttpPost("run")]
    public async Task<IActionResult> RunEvaluation(
        [FromBody] EvaluationRequest request)
    {
        var results = await _evaluationService.EvaluateAsync(request);

        return Ok(results);
    }
}
