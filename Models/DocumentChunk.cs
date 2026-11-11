namespace DocumentRAG.Models;

public class DocumentChunk
{
    public int ChunkIndex { get; set; }

    public string Text { get; set; } = string.Empty;

    public int WordCount { get; set; }
}
