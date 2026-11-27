using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class QdrantService : IQdrantService
{
    private readonly HttpClient _httpClient;

    private const float MinimumSimilarityScore = 0.50f;

    public QdrantService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task DeleteDocumentChunksAsync(Guid documentId)
    {
        var request = new
        {
            filter = new
            {
                must = new[]
                {
                new
                {
                    key = "documentId",
                    match = new
                    {
                        value = documentId
                    }
                }
            }
            }
        };

        var response = await _httpClient.PostAsJsonAsync(
            "collections/documents/points/delete?wait=true",
            request);

        response.EnsureSuccessStatusCode();
    }




    public async Task<List<RetrievedChunk>> SearchSimilarChunksAsync(
     float[] queryEmbedding,
     int topK = 3,
     Guid? documentId = null,
     float? minimumSimilarityScore = null)
    {

        var effectiveThreshold =
    minimumSimilarityScore ?? MinimumSimilarityScore;

        object? filter = null;

        // 1. Apply document filter only when documentId is provided
        if (documentId.HasValue)
        {
            filter = new
            {
                must = new[]
                {
                new
                {
                    key = "documentId",
                    match = new
                    {
                        value = documentId.Value.ToString()
                    }
                }
            }
            };
        }

        // 2. Create Qdrant search request
        var request = new
        {
            vector = queryEmbedding,
            limit = topK,
            filter,
            with_payload = true,
            with_vector = false
        };

        // 3. Execute vector search
        var response = await _httpClient.PostAsJsonAsync(
            "collections/documents/points/search",
            request);

        response.EnsureSuccessStatusCode();

        var result = await response.Content
            .ReadFromJsonAsync<QdrantSearchResponse>();

        if (result?.Result == null)
            return [];

        Console.WriteLine(
            $"Search document filter: {documentId?.ToString() ?? "All documents"}");

        Console.WriteLine(
      $"Minimum similarity threshold: {effectiveThreshold}");

        var filteredChunks = new List<RetrievedChunk>();

        // 4. Process Qdrant results
        foreach (var point in result.Result)
        {
            Console.WriteLine(
                $"File: {point.Payload.FileName}, " +
                $"Chunk: {point.Payload.ChunkIndex}, " +
                $"Score: {point.Score}, " +
                $"Passed: {point.Score >= MinimumSimilarityScore}");

            // 5. Apply similarity threshold
            if (point.Score < effectiveThreshold)
                continue;

            // 6. Validate parent metadata
            if (!Guid.TryParse(point.Payload.ParentId, out var parentId) ||
                string.IsNullOrWhiteSpace(point.Payload.ParentText))
            {
                Console.WriteLine(
                    $"Skipping legacy vector result. " +
                    $"File: {point.Payload.FileName}, " +
                    $"Chunk: {point.Payload.ChunkIndex}");

                continue;
            }

            // 7. Create retrieved chunk
            filteredChunks.Add(new RetrievedChunk
            {
                DocumentId = Guid.Parse(point.Payload.DocumentId),
                DocumentHash = point.Payload.DocumentHash,
                FileName = point.Payload.FileName,
                ChunkIndex = point.Payload.ChunkIndex,
                Text = point.Payload.Text,
                Score = point.Score,

                // Parent information
                ParentId = parentId,
                ParentChunkIndex = point.Payload.ParentChunkIndex,
                ParentText = point.Payload.ParentText
            });
        }

        Console.WriteLine(
            $"Chunks after threshold and parent metadata filtering: {filteredChunks.Count}");

        return filteredChunks;
    }


    public async Task<bool> DocumentExistsAsync(string documentHash)
    {
        var request = new
        {
            filter = new
            {
                must = new[]
                {
                    new
                    {
                        key = "documentHash",
                        match = new { value = documentHash }
                    }
                }
            },
            limit = 1,
            with_payload = false,
            with_vector = false
        };

        var response = await _httpClient.PostAsJsonAsync(
            "collections/documents/points/scroll",
            request);

        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<ScrollResponse>();

        return result?.Result?.Points?.Count > 0;
    }

    public async Task<Guid?> GetDocumentIdByFileNameAsync(string fileName)
    {
        var request = new
        {
            filter = new
            {
                must = new[]
                {
                new
                {
                    key = "fileName",
                    match = new { value = fileName }
                }
            }
            },
            limit = 1,
            with_payload = true,
            with_vector = false
        };

        var response = await _httpClient.PostAsJsonAsync(
            "collections/documents/points/scroll",
            request);

        if (!response.IsSuccessStatusCode)
        {
            var errorMessage =
                await response.Content.ReadAsStringAsync();

            throw new HttpRequestException(
                $"Qdrant scroll failed. " +
                $"Status: {(int)response.StatusCode}. " +
                $"Response: {errorMessage}");
        }

        var result = await response.Content.ReadFromJsonAsync<ScrollResponse>();

        var point = result?.Result?.Points?.FirstOrDefault();

        if (point == null)
            return null;

        return point.Payload.DocumentId;
    }



    public async Task StoreChunksAsync(
        Guid documentId,
        string documentHash,
        string fileName,
        List<DocumentChunk> chunks,
        float[][] embeddings)
    {
        if (chunks.Count != embeddings.Length)
            throw new ArgumentException(
                "Chunk count and embedding count must match.");

        var points = chunks.Select((chunk, index) => new
        {
            id = Guid.NewGuid(),

            // Embedding is generated from child text only.
            vector = embeddings[index],

            payload = new
            {
                documentId = documentId.ToString(),
                documentHash,
                fileName,

                // Child information
                chunkIndex = chunk.ChunkIndex,
                text = chunk.Text,

                // Parent information
                parentId = chunk.ParentId.ToString(),
                parentChunkIndex = chunk.ParentChunkIndex,
                parentText = chunk.ParentText
            }
        }).ToArray();

        var request = new { points };

        var response = await _httpClient.PutAsJsonAsync(
            "collections/documents/points?wait=true",
            request);

        response.EnsureSuccessStatusCode();
    }




    public async Task<List<RetrievedChunk>> SearchKeywordChunksAsync(
        string question,
        int topK = 3,
        Guid? documentId = null)
    {
        // 1. Remove common words
        var stopWords = new HashSet<string>
    {
        "what", "are", "the", "for", "is",
        "a", "an", "of", "to", "in",
        "how", "do", "does", "should",
        "can", "when", "who", "and"
    };

        // 2. Extract meaningful search terms
        var searchTerms = question
            .ToLowerInvariant()
            .Split(
                new[] { ' ', '\t', '\r', '\n', '.', ',', '?', '!' },
                StringSplitOptions.RemoveEmptyEntries)
            .Where(term => !stopWords.Contains(term))
            .Distinct()
            .ToList();

        if (searchTerms.Count == 0)
            return new List<RetrievedChunk>();

        // 3. Create Qdrant keyword conditions
        var shouldConditions = searchTerms
            .Select(term => (object)new
            {
                key = "text",
                match = new { text = term }
            })
            .ToList();

        var mustConditions = new List<object>();

        // 4. Apply optional document filter
        if (documentId.HasValue)
        {
            mustConditions.Add(new
            {
                key = "documentId",
                match = new
                {
                    value = documentId.Value.ToString()
                }
            });
        }

        var request = new
        {
            filter = new
            {
                must = mustConditions,
                should = shouldConditions
            },
            limit = 100,
            with_payload = true,
            with_vector = false
        };

        // 5. Execute Qdrant scroll
        var response = await _httpClient.PostAsJsonAsync(
            "collections/documents/points/scroll",
            request);

        response.EnsureSuccessStatusCode();

        var result = await response.Content
            .ReadFromJsonAsync<JsonElement>();

        var points = result
            .GetProperty("result")
            .GetProperty("points");

        var chunks = new List<RetrievedChunk>();

        // 6. Process every matching chunk
        foreach (var point in points.EnumerateArray())
        {
            var payload = point.GetProperty("payload");

            // Skip legacy chunks without parent metadata
            if (!payload.TryGetProperty("parentId", out var parentIdElement) ||
                !payload.TryGetProperty("parentChunkIndex", out var parentIndexElement) ||
                !payload.TryGetProperty("parentText", out var parentTextElement))
            {
                Console.WriteLine(
                    "Skipping legacy chunk without parent metadata.");

                continue;
            }

            var text = payload
                .GetProperty("text")
                .GetString() ?? string.Empty;

            var lowerText = text.ToLowerInvariant();
            var contentTerms = Regex
                .Matches(lowerText, @"\b[\p{L}\p{N}]+\b")
                .Cast<Match>()
                .Select(match => match.Value)
                .ToHashSet();

            var matchedTerms = searchTerms.Count(
                term => contentTerms.Contains(term));

            // 7. Create retrieved chunk
            chunks.Add(new RetrievedChunk
            {
                DocumentId = Guid.Parse(
                    payload.GetProperty("documentId").GetString()!),

                DocumentHash = payload
                    .GetProperty("documentHash").GetString()!,

                FileName = payload
                    .GetProperty("fileName").GetString()!,

                ChunkIndex = payload
                    .GetProperty("chunkIndex").GetInt32(),

                Text = text,

                Score = matchedTerms,

                // Parent information
                ParentId = Guid.Parse(parentIdElement.GetString()!),

                ParentChunkIndex = parentIndexElement.GetInt32(),

                ParentText = parentTextElement.GetString()!
            });
        }

        // 8. Sort by keyword match count
        var rankedChunks = chunks
            .OrderByDescending(chunk => chunk.Score)
            .Take(topK)
            .ToList();

        Console.WriteLine(
            $"Keyword search returned {rankedChunks.Count} chunks.");

        return rankedChunks;
    }


    private class ScrollResponse
    {
        public ScrollResult? Result { get; set; }
    }

    private class ScrollResult
    {
        public List<ScrollPoint>? Points { get; set; }
    }

    private class ScrollPoint
    {
        public ScrollPayload Payload { get; set; } = new();
    }

    private class ScrollPayload
    {
        public Guid DocumentId { get; set; }
    }
    private class QdrantSearchResponse
    {
        public List<QdrantSearchPoint> Result { get; set; } = [];
    }

    private class QdrantSearchPoint
    {
        public float Score { get; set; }

        public QdrantSearchPayload Payload { get; set; } = new();
    }

    private class QdrantSearchPayload
    {
        public string DocumentId { get; set; } = string.Empty;

        public string DocumentHash { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public int ChunkIndex { get; set; }

        public string Text { get; set; } = string.Empty;

        public string ParentId { get; set; } = string.Empty;

        public int ParentChunkIndex { get; set; }

        public string ParentText { get; set; } = string.Empty;
    }
}