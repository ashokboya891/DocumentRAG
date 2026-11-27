
using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class TextChunker : ITextChunker
{
    private readonly int ParentChunkSize;

    private readonly int ChildChunkSize;

    private readonly int OverlapSize;

    public TextChunker(Microsoft.Extensions.Options.IOptions<DocumentRAG.Models.Options.RagOptions> options)
    {
        var chunking = options.Value.Chunking;

        ParentChunkSize = Math.Max(50, chunking.ParentChunkWords);
        ChildChunkSize = Math.Clamp(chunking.ChildChunkWords, 20, ParentChunkSize);
        // Overlap must be smaller than the child size or the loop never advances.
        OverlapSize = Math.Clamp(chunking.ChildOverlapWords, 0, ChildChunkSize - 1);
    }

    public List<DocumentChunk> ChunkText(string text)
    {
        var chunks = new List<DocumentChunk>();

        if (string.IsNullOrWhiteSpace(text))
            return chunks;

        var words = text.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries);

        int parentStartIndex = 0;
        int parentChunkIndex = 0;
        int childChunkIndex = 0;

        while (parentStartIndex < words.Length)
        {
            var parentWords = words
                .Skip(parentStartIndex)
                .Take(ParentChunkSize)
                .ToArray();

            string parentText = string.Join(" ", parentWords);

            Guid parentId = Guid.NewGuid();

            int childStartIndex = 0;

            while (childStartIndex < parentWords.Length)
            {
                var childWords = parentWords
                    .Skip(childStartIndex)
                    .Take(ChildChunkSize)
                    .ToArray();

                chunks.Add(new DocumentChunk
                {
                    ChunkIndex = childChunkIndex,

                    ParentId = parentId,

                    ParentChunkIndex = parentChunkIndex,

                    Text = string.Join(" ", childWords),

                    WordCount = childWords.Length,

                    ParentText = parentText
                });

                childChunkIndex++;

                if (childStartIndex + childWords.Length >= parentWords.Length)
                    break;

                childStartIndex += ChildChunkSize - OverlapSize;
            }

            parentStartIndex += ParentChunkSize;

            parentChunkIndex++;
        }

        return chunks;
    }
}
