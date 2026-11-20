using DocumentRAG.Models.Evaluation;

namespace DocumentRAG.Services.Interfaces
{
    public interface IEvaluationService
    {
        Task<AggregateEvaluationReport> EvaluateAsync(
                  EvaluationRequest request);
    }
}
