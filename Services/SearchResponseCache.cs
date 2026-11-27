using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services;

/// <summary>
/// In-memory cache of complete search responses. A repeated question skips retrieval,
/// reranking and LLM generation entirely. Entries are keyed by a version number that
/// is bumped on every document upload, so answers never outlive the documents they
/// were generated from.
/// </summary>
public class SearchResponseCache
{
    private readonly IMemoryCache _cache;
    private readonly TimeSpan _ttl;
    private long _version;

    public SearchResponseCache(IMemoryCache cache, IOptions<RagOptions> options)
    {
        _cache = cache;
        _ttl = TimeSpan.FromMinutes(Math.Max(0, options.Value.ResponseCacheMinutes));
    }

    public bool Enabled => _ttl > TimeSpan.Zero;

    public bool TryGet(SearchRequest request, out object? response)
    {
        response = null;
        return Enabled && _cache.TryGetValue(Key(request), out response);
    }

    public void Set(SearchRequest request, object response)
    {
        if (Enabled)
            _cache.Set(Key(request), response, _ttl);
    }

    /// <summary>Invalidate all cached answers (call after the document set changes).</summary>
    public void Invalidate() => Interlocked.Increment(ref _version);

    private string Key(SearchRequest request)
    {
        // Normalize case and whitespace so trivially different spellings share an entry.
        var question = string.Join(' ', request.Question
            .ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return string.Join('|',
            "search",
            Interlocked.Read(ref _version),
            question,
            request.DocumentId,
            request.RerankingMode?.ToLowerInvariant(),
            request.TopK,
            request.IncludeDiagnostics);
    }
}
