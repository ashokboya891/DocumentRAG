namespace DocumentRAG.Services.Interfaces
{
    public interface IQueryRewritingService
    {
        Task<string> RewriteQueryAsync(string question, CancellationToken cancellationToken = default);

        /// <summary>Up to <paramref name="count"/> alternative phrasings for multi-query retrieval (may be empty).</summary>
        Task<List<string>> GenerateQueryVariantsAsync(string question, int count, CancellationToken cancellationToken = default);
    }
}
