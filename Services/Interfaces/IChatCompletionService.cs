using DocumentRAG.Models;

namespace DocumentRAG.Services.Interfaces
{
    public interface IChatCompletionService
    {
        Task<string> GenerateAnswerAsync(string question, List<RetrievedChunk> context);

        Task<string> GenerateCompletionAsync(string prompt);

    }
}
