using System.Diagnostics;
using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public static class RerankingModes
{
    public const string Baseline = "Baseline";
    public const string Llm = "LLM";
    public const string CrossEncoder = "CrossEncoder";

    public static readonly string[] All = [Baseline, Llm, CrossEncoder];

    public static string Normalize(string? mode) =>
        mode?.Trim().ToUpperInvariant() switch
        {
            "BASELINE" or "NONE" => Baseline,
            "LLM" or "GEMMA" => Llm,
            "CROSSENCODER" or "CROSS-ENCODER" or "CROSS_ENCODER" => CrossEncoder,
            _ => throw new ArgumentException(
                $"Invalid reranking mode '{mode}'. Supported: {string.Join(", ", All)}.")
        };
}

public record RerankOutcome(
    List<RetrievedChunk> Chunks,
    string RequestedMode,
    string AppliedMode,
    bool FellBack,
    double ElapsedMilliseconds,
    string? Error);

/// <summary>
/// Selects the reranking strategy and guarantees an answer: if the Cross-Encoder
/// service or the LLM is unavailable, it falls back to the fused retrieval order
/// instead of failing the user request.
/// </summary>
public class RerankerRouter
{
    private readonly IRerankingService _llmReranker;
    private readonly ICrossEncoderService _crossEncoder;
    private readonly ILogger<RerankerRouter> _logger;

    public RerankerRouter(
        IRerankingService llmReranker,
        ICrossEncoderService crossEncoder,
        ILogger<RerankerRouter> logger)
    {
        _llmReranker = llmReranker;
        _crossEncoder = crossEncoder;
        _logger = logger;
    }

    public async Task<RerankOutcome> RerankAsync(
        string mode,
        string question,
        List<RetrievedChunk> candidates,
        int topK,
        float minRerankScore = 0,
        CancellationToken cancellationToken = default)
    {
        var normalized = RerankingModes.Normalize(mode);
        var timer = Stopwatch.StartNew();

        if (candidates.Count == 0)
            return new RerankOutcome([], normalized, normalized, false, 0, null);

        try
        {
            var chunks = normalized switch
            {
                RerankingModes.Llm => await _llmReranker.RerankAsync(question, candidates, topK, cancellationToken),
                RerankingModes.CrossEncoder => await _crossEncoder.RerankAsync(question, candidates, topK, cancellationToken),
                _ => Baseline(candidates, topK)
            };

            if (normalized != RerankingModes.Baseline && minRerankScore > 0)
            {
                var filtered = chunks.Where(c => c.RerankScore >= minRerankScore).ToList();

                // Never filter down to nothing: keep the single best chunk so the
                // answer step can still decide "not found" from real context.
                chunks = filtered.Count > 0 ? filtered : chunks.Take(1).ToList();
            }

            return new RerankOutcome(chunks, normalized, normalized, false, timer.Elapsed.TotalMilliseconds, null);
        }
        // Any provider failure (HTTP, timeout, Anthropic SDK exception, bad output) degrades
        // gracefully; only a genuine caller cancellation propagates.
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                ex,
                "{Mode} reranking failed; falling back to fused retrieval order.",
                normalized);

            return new RerankOutcome(
                Baseline(candidates, topK),
                normalized,
                RerankingModes.Baseline,
                true,
                timer.Elapsed.TotalMilliseconds,
                ex.Message);
        }
    }

    private static List<RetrievedChunk> Baseline(List<RetrievedChunk> candidates, int topK) =>
        candidates.Take(topK).Select(c => c.Clone()).ToList();
}
