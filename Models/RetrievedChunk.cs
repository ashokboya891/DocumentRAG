namespace DocumentRAG.Models
{
    public class RetrievedChunk
    {
        public Guid DocumentId { get; set; }

        public string DocumentHash { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public int ChunkIndex { get; set; }

        public string Text { get; set; } = string.Empty;

        // Score of the current stage (vector similarity, BM25, or fused RRF score).
        public float Score { get; set; }

        // Reranker score (LLM: 0-1, Cross-Encoder: sigmoid-normalized 0-1).
        public float RerankScore { get; set; }

        // Diagnostics: per-retriever scores and 1-based ranks (0 = not returned by that retriever).
        public float VectorScore { get; set; }

        public float KeywordScore { get; set; }

        public int VectorRank { get; set; }

        public int KeywordRank { get; set; }

        public Guid ParentId { get; set; }

        public int ParentChunkIndex { get; set; }

        public string ParentText { get; set; } = string.Empty;

        public string Key => $"{DocumentId}:{ChunkIndex}";

        /// <summary>
        /// Shallow copy so rerankers can set scores without leaking state
        /// into other strategies that share the same candidate list.
        /// </summary>
        public RetrievedChunk Clone() => (RetrievedChunk)MemberwiseClone();
    }
}
