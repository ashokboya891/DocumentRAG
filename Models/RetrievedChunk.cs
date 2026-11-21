namespace DocumentRAG.Models
{
    public class RetrievedChunk
    {
        public Guid DocumentId { get; set; }

        public string DocumentHash { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public int ChunkIndex { get; set; }

        public string Text { get; set; } = string.Empty;

        // Original Qdrant similarity score
        public float Score { get; set; }

        // LLM reranking score
        public float RerankScore { get; set; }
    }
}
