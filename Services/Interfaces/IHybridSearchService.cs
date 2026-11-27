using DocumentRAG.Models;

namespace DocumentRAG.Services.Interfaces
{
    public interface IHybridSearchService
    {
        /// <summary>Weighted RRF over a vector list and a keyword list (weights from configuration).</summary>
        List<RetrievedChunk> CombineResults(
            List<RetrievedChunk> vectorResults,
            List<RetrievedChunk> keywordResults,
            int topK = 3);

        /// <summary>Weighted RRF over any number of ranked lists.</summary>
        List<RetrievedChunk> Fuse(
            IEnumerable<(List<RetrievedChunk> Results, double Weight)> rankedLists,
            int topK);
    }
}
