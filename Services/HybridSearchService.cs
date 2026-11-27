using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services
{
    /// <summary>
    /// Weighted Reciprocal Rank Fusion:
    ///   score(d) = Σ_lists weight_list / (k + rank_list(d))
    /// Rank-based, so it needs no normalization between cosine similarity and BM25 scores.
    /// </summary>
    public class HybridSearchService : IHybridSearchService
    {
        private readonly RrfOptions _options;

        public HybridSearchService(IOptions<RagOptions> options)
        {
            _options = options.Value.Rrf;
        }

        public List<RetrievedChunk> CombineResults(
            List<RetrievedChunk> vectorResults,
            List<RetrievedChunk> keywordResults,
            int topK = 3)
            => Fuse(
                [(vectorResults, _options.VectorWeight), (keywordResults, _options.KeywordWeight)],
                topK);

        public List<RetrievedChunk> Fuse(
            IEnumerable<(List<RetrievedChunk> Results, double Weight)> rankedLists,
            int topK)
        {
            var fused = new Dictionary<string, (RetrievedChunk Chunk, double Score)>();

            foreach (var (results, weight) in rankedLists)
            {
                if (weight <= 0)
                    continue;

                // A chunk can appear twice in one list only by mistake; count its best rank once.
                var seenInList = new HashSet<string>();

                for (var i = 0; i < results.Count; i++)
                {
                    var chunk = results[i];

                    if (!seenInList.Add(chunk.Key))
                        continue;

                    var contribution = weight / (_options.K + i + 1);

                    if (fused.TryGetValue(chunk.Key, out var existing))
                    {
                        MergeDiagnostics(existing.Chunk, chunk);
                        fused[chunk.Key] = (existing.Chunk, existing.Score + contribution);
                    }
                    else
                    {
                        fused[chunk.Key] = (chunk.Clone(), contribution);
                    }
                }
            }

            return fused.Values
                .OrderByDescending(x => x.Score)
                // Tie-break on raw vector similarity, which is the most reliable single signal.
                .ThenByDescending(x => x.Chunk.VectorScore)
                .Take(topK)
                .Select(x =>
                {
                    x.Chunk.Score = (float)x.Score;
                    return x.Chunk;
                })
                .ToList();
        }

        private static void MergeDiagnostics(RetrievedChunk target, RetrievedChunk source)
        {
            if (source.VectorScore > target.VectorScore)
                target.VectorScore = source.VectorScore;

            if (source.KeywordScore > target.KeywordScore)
                target.KeywordScore = source.KeywordScore;

            if (source.VectorRank > 0 && (target.VectorRank == 0 || source.VectorRank < target.VectorRank))
                target.VectorRank = source.VectorRank;

            if (source.KeywordRank > 0 && (target.KeywordRank == 0 || source.KeywordRank < target.KeywordRank))
                target.KeywordRank = source.KeywordRank;
        }
    }
}
