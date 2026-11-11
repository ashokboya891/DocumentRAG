
using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class TextChunker : ITextChunker
{
    private const int ChunkSize = 200;
    private const int OverlapSize = 40;

    public List<DocumentChunk> ChunkText(string text)
    {
        var chunks = new List<DocumentChunk>();

        if (string.IsNullOrWhiteSpace(text))
            return chunks;

        var words = text.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries);

        int startIndex = 0;
        int chunkIndex = 0;

        while (startIndex < words.Length)
        {
            var currentWords = words
                .Skip(startIndex)
                .Take(ChunkSize)
                .ToArray();

            chunks.Add(new DocumentChunk
            {
                ChunkIndex = chunkIndex,
                Text = string.Join(" ", currentWords),
                WordCount = currentWords.Length
            });

            chunkIndex++;

            // Stop if this chunk contains the remaining words.
            if (startIndex + currentWords.Length >= words.Length)
                break;

            // Move forward by 160 words.
            startIndex += ChunkSize - OverlapSize;
        }

        return chunks;
    }
}
