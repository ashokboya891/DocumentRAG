using System.Net.Http.Json;
using System.Text.Json;
using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services;

public class QdrantService : IQdrantService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<QdrantService> _logger;
    private readonly RagOptions _ragOptions;
    private readonly string _collection;

    public QdrantService(
        HttpClient httpClient,
        IOptions<RagOptions> ragOptions,
        IOptions<QdrantOptions> qdrantOptions,
        ILogger<QdrantService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        _ragOptions = ragOptions.Value;
        _collection = qdrantOptions.Value.CollectionName;
    }

    private string Path(string suffix) => $"collections/{_collection}/{suffix}";

    public async Task DeleteDocumentChunksAsync(Guid documentId)
    {
        var request = new
        {
            filter = new
            {
                must = new[] { MatchValue("documentId", documentId.ToString()) }
            }
        };

        var response = await _httpClient.PostAsJsonAsync(
            Path("points/delete?wait=true"),
            request);

        response.EnsureSuccessStatusCode();
    }

    public async Task<List<RetrievedChunk>> SearchSimilarChunksAsync(
        float[] queryEmbedding,
        int topK = 3,
        Guid? documentId = null,
        float? minimumSimilarityScore = null,
        CancellationToken cancellationToken = default)
    {
        var threshold = minimumSimilarityScore ?? _ragOptions.MinVectorScore;

        var request = new
        {
            vector = queryEmbedding,
            limit = topK,
            filter = documentId.HasValue
                ? new { must = new[] { MatchValue("documentId", documentId.Value.ToString()) } }
                : null,
            // Let Qdrant apply the threshold server-side.
            score_threshold = threshold,
            with_payload = true,
            with_vector = false
        };

        var response = await _httpClient.PostAsJsonAsync(
            Path("points/search"),
            request,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var result = await response.Content
            .ReadFromJsonAsync<QdrantSearchResponse>(cancellationToken);

        if (result?.Result == null)
            return [];

        var chunks = new List<RetrievedChunk>();
        var skippedLegacy = 0;

        foreach (var point in result.Result)
        {
            var chunk = ToChunk(point.Payload, point.Score);

            if (chunk == null)
            {
                skippedLegacy++;
                continue;
            }

            chunk.VectorScore = point.Score;
            chunk.VectorRank = chunks.Count + 1;
            chunks.Add(chunk);
        }

        _logger.LogInformation(
            "Vector search: {Count} hits >= {Threshold} (top score {Top:F3}, skipped legacy {Legacy}).",
            chunks.Count,
            threshold,
            chunks.FirstOrDefault()?.Score ?? 0,
            skippedLegacy);

        return chunks;
    }

    public async Task<bool> DocumentExistsAsync(string documentHash)
    {
        var request = new
        {
            filter = new { must = new[] { MatchValue("documentHash", documentHash) } },
            limit = 1,
            with_payload = false,
            with_vector = false
        };

        var response = await _httpClient.PostAsJsonAsync(Path("points/scroll"), request);

        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();

        return result.GetProperty("result").GetProperty("points").GetArrayLength() > 0;
    }

    public async Task<Guid?> GetDocumentIdByFileNameAsync(string fileName)
    {
        var request = new
        {
            filter = new { must = new[] { MatchValue("fileName", fileName) } },
            limit = 1,
            with_payload = true,
            with_vector = false
        };

        var response = await _httpClient.PostAsJsonAsync(Path("points/scroll"), request);

        if (!response.IsSuccessStatusCode)
        {
            var errorMessage = await response.Content.ReadAsStringAsync();

            throw new HttpRequestException(
                $"Qdrant scroll failed. Status: {(int)response.StatusCode}. Response: {errorMessage}");
        }

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();

        var points = result.GetProperty("result").GetProperty("points");

        if (points.GetArrayLength() == 0)
            return null;

        var id = points[0].GetProperty("payload").GetProperty("documentId").GetString();

        return Guid.TryParse(id, out var documentId) ? documentId : null;
    }

    public async Task StoreChunksAsync(
        Guid documentId,
        string documentHash,
        string fileName,
        List<DocumentChunk> chunks,
        float[][] embeddings)
    {
        if (chunks.Count != embeddings.Length)
            throw new ArgumentException("Chunk count and embedding count must match.");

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
                chunkIndex = chunk.ChunkIndex,
                text = chunk.Text,
                wordCount = chunk.WordCount,
                parentId = chunk.ParentId.ToString(),
                parentChunkIndex = chunk.ParentChunkIndex,
                parentText = chunk.ParentText
            }
        }).ToArray();

        // Upsert in batches so large documents do not create one huge request.
        foreach (var batch in points.Chunk(128))
        {
            var response = await _httpClient.PutAsJsonAsync(
                Path("points?wait=true"),
                new { points = batch });

            response.EnsureSuccessStatusCode();
        }
    }

    /// <summary>
    /// All indexed chunks (paged scroll). Used to validate evaluation labels.</summary>
    public async Task<List<RetrievedChunk>> GetAllChunksAsync(CancellationToken cancellationToken = default)
    {
        var chunks = new List<RetrievedChunk>();
        object? offset = null;

        do
        {
            var request = new Dictionary<string, object?>
            {
                ["limit"] = 256,
                ["with_payload"] = true,
                ["with_vector"] = false
            };

            if (offset != null)
                request["offset"] = offset;

            var response = await _httpClient.PostAsJsonAsync(Path("points/scroll"), request, cancellationToken);
            response.EnsureSuccessStatusCode();

            var result = (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("result");

            foreach (var point in result.GetProperty("points").EnumerateArray())
            {
                var payload = point.GetProperty("payload").Deserialize<QdrantSearchPayload>(JsonOptions);
                var chunk = payload == null ? null : ToChunk(payload, 0);

                if (chunk != null)
                    chunks.Add(chunk);
            }

            offset = result.TryGetProperty("next_page_offset", out var next) && next.ValueKind != JsonValueKind.Null
                ? next.Clone()
                : null;
        }
        while (offset != null);

        return chunks;
    }

    /// <summary>
    /// Keyword retrieval with real BM25 ranking.
    /// Qdrant's full-text index finds candidate points that contain any query term;
    /// BM25 (with collection-level document frequencies from the count API) ranks them.
    /// The previous implementation ranked by raw matched-term count over an unordered scroll,
    /// so with more than 100 matches the best chunks could be missed entirely.
    /// </summary>
    public async Task<List<RetrievedChunk>> SearchKeywordChunksAsync(
        string question,
        int topK = 3,
        Guid? documentId = null,
        CancellationToken cancellationToken = default)
    {
        var terms = TextTokenizer.QueryTerms(question);

        if (terms.Count == 0)
            return [];

        var must = new List<object>();

        if (documentId.HasValue)
            must.Add(MatchValue("documentId", documentId.Value.ToString()));

        var request = new
        {
            filter = new
            {
                must,
                should = terms.Select(term => (object)new { key = "text", match = new { text = term } }).ToList()
            },
            limit = _ragOptions.Bm25.MaxScrollPoints,
            with_payload = true,
            with_vector = false
        };

        var response = await _httpClient.PostAsJsonAsync(
            Path("points/scroll"),
            request,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        var points = result.GetProperty("result").GetProperty("points");

        var candidates = new List<(RetrievedChunk Chunk, List<string> Tokens)>();

        foreach (var point in points.EnumerateArray())
        {
            var payload = point.GetProperty("payload").Deserialize<QdrantSearchPayload>(JsonOptions);

            var chunk = payload == null ? null : ToChunk(payload, 0);

            if (chunk == null)
                continue;

            candidates.Add((chunk, TextTokenizer.Tokenize(chunk.Text)));
        }

        if (candidates.Count == 0)
            return [];

        // Collection statistics for IDF. Fall back to candidate-set statistics if counting fails.
        var (totalDocs, documentFrequencies) =
            await GetTermStatisticsAsync(terms, must, candidates.Select(c => c.Tokens).ToList(), cancellationToken);

        var averageLength = candidates.Average(c => c.Tokens.Count);
        var k1 = _ragOptions.Bm25.K1;
        var b = _ragOptions.Bm25.B;

        foreach (var (chunk, tokens) in candidates)
        {
            var termFrequencies = tokens
                .GroupBy(t => t)
                .ToDictionary(g => g.Key, g => g.Count());

            double score = 0;

            foreach (var term in terms)
            {
                if (!termFrequencies.TryGetValue(term, out var tf))
                    continue;

                var df = Math.Max(1, documentFrequencies.GetValueOrDefault(term, 1));
                var idf = Math.Log(1 + (totalDocs - df + 0.5) / (df + 0.5));
                var norm = tf * (k1 + 1) / (tf + k1 * (1 - b + b * tokens.Count / averageLength));

                score += idf * norm;
            }

            chunk.Score = (float)score;
            chunk.KeywordScore = (float)score;
        }

        var ranked = candidates
            .Select(c => c.Chunk)
            .Where(c => c.Score > 0)
            .OrderByDescending(c => c.Score)
            .Take(topK)
            .ToList();

        for (var i = 0; i < ranked.Count; i++)
            ranked[i].KeywordRank = i + 1;

        _logger.LogInformation(
            "Keyword (BM25) search: terms [{Terms}], {Candidates} candidates, returned {Count}.",
            string.Join(", ", terms),
            candidates.Count,
            ranked.Count);

        return ranked;
    }

    private async Task<(long TotalDocs, Dictionary<string, long> DocumentFrequencies)> GetTermStatisticsAsync(
        List<string> terms,
        List<object> must,
        List<List<string>> candidateTokens,
        CancellationToken cancellationToken)
    {
        try
        {
            var totalTask = CountAsync(must, cancellationToken);

            var termTasks = terms.ToDictionary(
                term => term,
                term => CountAsync(
                    [.. must, new { key = "text", match = new { text = term } }],
                    cancellationToken));

            await Task.WhenAll(termTasks.Values.Append(totalTask));

            return (totalTask.Result, termTasks.ToDictionary(kv => kv.Key, kv => kv.Value.Result));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException)
        {
            _logger.LogWarning(ex, "Qdrant count failed; using candidate-set BM25 statistics.");

            var sets = candidateTokens.Select(t => t.ToHashSet()).ToList();

            return (
                sets.Count,
                terms.ToDictionary(term => term, term => (long)sets.Count(s => s.Contains(term))));
        }
    }

    private async Task<long> CountAsync(List<object> must, CancellationToken cancellationToken)
    {
        var response = await _httpClient.PostAsJsonAsync(
            Path("points/count"),
            new { filter = new { must }, exact = true },
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        return json.GetProperty("result").GetProperty("count").GetInt64();
    }

    public async Task<List<StoredDocument>> ListDocumentsAsync(CancellationToken cancellationToken = default)
    {
        // documentId -> (file name, number of chunks)
        var fileNames = new Dictionary<string, string>();
        var counts = new Dictionary<string, int>();

        var fields = new[] { "documentId", "fileName" };

        await ScrollAsync(fields, point =>
        {
            if (!point.TryGetProperty("payload", out var payload) ||
                !payload.TryGetProperty("documentId", out var idElement))
            {
                return;
            }

            var id = idElement.GetString() ?? "";

            if (!counts.ContainsKey(id))
            {
                counts[id] = 0;
                var name = "";

                if (payload.TryGetProperty("fileName", out var nameElement))
                {
                    name = nameElement.GetString() ?? "";
                }

                fileNames[id] = name;
            }

            counts[id] = counts[id] + 1;
        }, cancellationToken);

        var documents = new List<StoredDocument>();

        foreach (var entry in counts)
        {
            if (Guid.TryParse(entry.Key, out var documentId))
            {
                documents.Add(new StoredDocument(documentId, fileNames[entry.Key], entry.Value));
            }
        }

        documents.Sort((a, b) => string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase));
        return documents;
    }

    public async Task<int> DeleteAllChunksAsync(CancellationToken cancellationToken = default)
    {
        // 1. Collect the id of every point. (The collection itself stays: it was created by hand
        //    with the right vector size, and the app expects it to exist.)
        var ids = new List<JsonElement>();

        await ScrollAsync(null, point => ids.Add(point.GetProperty("id").Clone()), cancellationToken);

        // 2. Delete them by id, in batches.
        foreach (var batch in ids.Chunk(256))
        {
            var response = await _httpClient.PostAsJsonAsync(
                Path("points/delete?wait=true"),
                new { points = batch },
                cancellationToken);

            response.EnsureSuccessStatusCode();
        }

        _logger.LogWarning("Deleted all {Count} chunks from the {Collection} collection.", ids.Count, _collection);
        return ids.Count;
    }

    /// <summary>Walks through every point, page by page. payloadFields null = no payload, ids only.</summary>
    private async Task ScrollAsync(string[]? payloadFields, Action<JsonElement> onPoint, CancellationToken cancellationToken)
    {
        object? offset = null;

        do
        {
            var request = new Dictionary<string, object?>
            {
                ["limit"] = 256,
                ["with_vector"] = false
            };

            if (payloadFields == null)
            {
                request["with_payload"] = false;
            }
            else
            {
                request["with_payload"] = payloadFields;
            }

            if (offset != null)
            {
                request["offset"] = offset;
            }

            var response = await _httpClient.PostAsJsonAsync(Path("points/scroll"), request, cancellationToken);
            response.EnsureSuccessStatusCode();

            var result = (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("result");

            foreach (var point in result.GetProperty("points").EnumerateArray())
            {
                onPoint(point);
            }

            offset = null;

            if (result.TryGetProperty("next_page_offset", out var next) && next.ValueKind != JsonValueKind.Null)
            {
                offset = next.Clone();
            }
        }
        while (offset != null);
    }

    private static object MatchValue(string key, string value) =>
        new { key, match = new { value } };

    /// <summary>Maps a payload to a chunk; returns null for legacy points without parent metadata.</summary>
    private static RetrievedChunk? ToChunk(QdrantSearchPayload payload, float score)
    {
        if (!Guid.TryParse(payload.ParentId, out var parentId) ||
            !Guid.TryParse(payload.DocumentId, out var documentId) ||
            string.IsNullOrWhiteSpace(payload.ParentText))
        {
            return null;
        }

        return new RetrievedChunk
        {
            DocumentId = documentId,
            DocumentHash = payload.DocumentHash,
            FileName = payload.FileName,
            ChunkIndex = payload.ChunkIndex,
            Text = payload.Text,
            Score = score,
            ParentId = parentId,
            ParentChunkIndex = payload.ParentChunkIndex,
            ParentText = payload.ParentText
        };
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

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
