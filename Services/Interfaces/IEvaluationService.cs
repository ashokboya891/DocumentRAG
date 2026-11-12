using DocumentRAG.Models.Evaluation;

namespace DocumentRAG.Services.Interfaces
{
    public interface IEvaluationService
    {
        Task<List<EvaluationResult>> EvaluateAsync(
                 EvaluationRequest request);
    }
}
