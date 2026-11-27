using DocumentRAG.Models.Evaluation;

namespace DocumentRAG.Services.Interfaces
{
    public interface IEvaluationService
    {
        /// <summary>Evaluate a single reranking mode (request.RerankingMode).</summary>
        Task<AggregateEvaluationReport> EvaluateAsync(
            EvaluationRequest request,
            CancellationToken cancellationToken = default);

        /// <summary>Compare several reranking modes on identical candidate sets.</summary>
        Task<AggregateEvaluationReport> CompareAsync(
            EvaluationRequest request,
            CancellationToken cancellationToken = default);

        /// <summary>Check every dataset label against the indexed chunks (stale labels, missing documents).</summary>
        Task<DatasetValidationReport> ValidateDatasetAsync(CancellationToken cancellationToken = default);
    }
}
