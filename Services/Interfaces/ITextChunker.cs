using DocumentRAG.Models;

namespace DocumentRAG.Services.Interfaces
{
    public interface ITextChunker
    {
        List<DocumentChunk> ChunkText(string text);
    }
}
