namespace DocumentRAG.Services.Interfaces
{
    public interface IQueryRewritingService
    {
        Task<string> RewriteQueryAsync(string question);

    }
}
