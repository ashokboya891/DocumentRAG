using DocumentRAG.Models;

namespace DocumentRAG.Services.Interfaces
{
    public interface IHybridSearchService
    {
        List<RetrievedChunk> CombineResults(
           List<RetrievedChunk> vectorResults,
           List<RetrievedChunk> keywordResults,
           int topK = 3);
    }
}
