using DocumentRAG.Models.Evaluation;

namespace DocumentRAG.Services.Interfaces
{
    public interface IAnswerRelevanceEvaluationService
    {
        Task<AnswerRelevanceResult> EvaluateAsync(
            string question,
            string generatedAnswer,
            string? expectedAnswer = null,
            CancellationToken cancellationToken = default);
    }
}
