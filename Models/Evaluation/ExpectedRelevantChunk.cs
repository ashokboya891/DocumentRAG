namespace DocumentRAG.Models.Evaluation
{
    public class ExpectedRelevantChunk
    {
        public string SourceFile { get; set; } = string.Empty;

        public int ChunkIndex { get; set; }
    }
}
