using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;


using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services
{
    public class HybridSearchService : IHybridSearchService
    {
        private const int RankConstant = 60;

        
        public List<RetrievedChunk> CombineResults(
    List<RetrievedChunk> vectorResults,
    List<RetrievedChunk> keywordResults,
    int topK = 3)
        {
            var scores = new Dictionary<string, (RetrievedChunk Chunk, double Score)>();

            AddRankedResults(vectorResults, scores);
            AddRankedResults(keywordResults, scores);

            return scores.Values
                .OrderByDescending(x => x.Score)
                .Take(topK)
                .Select(x => new RetrievedChunk
                {
                    DocumentId = x.Chunk.DocumentId,
                    DocumentHash = x.Chunk.DocumentHash,
                    FileName = x.Chunk.FileName,
                    ChunkIndex = x.Chunk.ChunkIndex,
                    Text = x.Chunk.Text,
                    Score = (float)x.Score,
                    RerankScore = x.Chunk.RerankScore,

                    // Preserve parent information
                    ParentId = x.Chunk.ParentId,
                    ParentChunkIndex = x.Chunk.ParentChunkIndex,
                    ParentText = x.Chunk.ParentText
                })
                .ToList();
        }


        private static void AddRankedResults(
            List<RetrievedChunk> results,
            Dictionary<string, (RetrievedChunk Chunk, double Score)> scores)
        {
            for (int i = 0; i < results.Count; i++)
            {
                var chunk = results[i];
                var key = $"{chunk.DocumentId}:{chunk.ChunkIndex}";

                if (!scores.TryGetValue(key, out var existing))
                {
                    existing = (chunk, 0);
                }

                existing.Score += 1.0 / (RankConstant + i + 1);

                scores[key] = existing;
            }
        }
    }
}
