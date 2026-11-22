namespace DocumentRAG.Models;

public class DocumentChunk
{
    public int ChunkIndex { get; set; }

    public string Text { get; set; } = string.Empty;

    public int WordCount { get; set; }

    public Guid ParentId { get; set; }

    public int ParentChunkIndex { get; set; }

    public string ParentText { get; set; } = string.Empty;
}
