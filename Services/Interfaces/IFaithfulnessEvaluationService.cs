using DocumentRAG.Models.Evaluation;

namespace DocumentRAG.Services.Interfaces;

public interface IFaithfulnessEvaluationService
{
    Task<FaithfulnessResult> EvaluateAsync(
        string question,
        string context,
        string generatedAnswer,
        CancellationToken cancellationToken = default);
}
