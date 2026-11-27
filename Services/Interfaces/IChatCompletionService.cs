using DocumentRAG.Models;

namespace DocumentRAG.Services.Interfaces
{
    public interface IChatCompletionService
    {
        /// <summary>Provider name (Ollama, Claude) for logging and evaluation reports.</summary>
        string ProviderName { get; }

        /// <summary>Model identifier used by this provider.</summary>
        string ModelName { get; }

        /// <summary>Grounded answer generation over retrieved context.</summary>
        Task<string> GenerateAnswerAsync(
            string question,
            List<RetrievedChunk> context,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Raw completion. Defaults to JSON output, which is what the evaluators
        /// and rerankers expect; pass <see cref="CompletionOptions.Text"/> for prose.
        /// </summary>
        Task<string> GenerateCompletionAsync(
            string prompt,
            CompletionOptions? options = null,
            CancellationToken cancellationToken = default);
    }
}
