using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class QueryRewritingService : IQueryRewritingService
{
    private readonly IChatCompletionService _chatCompletionService;
    private readonly ILogger<QueryRewritingService> _logger;

    public QueryRewritingService(
        IChatCompletionService chatCompletionService,
        ILogger<QueryRewritingService> logger)
    {
        _chatCompletionService = chatCompletionService;
        _logger = logger;
    }

    public async Task<string> RewriteQueryAsync(
        string question,
        CancellationToken cancellationToken = default)
    {
        var prompt = $$"""
            You are a query rewriting assistant for a document search system.

            Rewrite the user's question into ONE clear, standalone search question.

            Strict rules:
            1. Preserve the exact intent of the original question.
            2. Expand informal words into the formal terms a policy document would use
               (e.g. "app is down" -> "system is unavailable", "boss" -> "manager").
            3. Do not answer the question.
            4. Do not add assumptions or new information.
            5. Never change the topic. If the question is not about workplace policies,
               keep its subject exactly as it is.
            6. Expand abbreviations (e.g. "wfh" -> "work from home", "pto" -> "paid time off").
            7. Return only the rewritten question as plain text on one line.

            Examples:
            Original: What if the attendance app is down?
            Rewritten: What should employees do if the attendance system is unavailable?

            Original: Who do I inform if I am late?
            Rewritten: Who should an employee notify when arriving late?

            Original: best way to learn guitar?
            Rewritten: What is the best way to learn to play the guitar?

            Original: How to apply leave?
            Rewritten: How should employees submit a leave request?

            Original: {{question}}
            Rewritten:
            """;

        string rewritten;

        try
        {
            // Plain text: forcing JSON here made every rewrite fall back to the original.
            rewritten = await _chatCompletionService.GenerateCompletionAsync(
                prompt,
                CompletionOptions.Text(maxTokens: 80),
                cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Query rewriting failed; using the original question.");
            return question;
        }

        rewritten = rewritten
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? string.Empty;

        if (rewritten.StartsWith("Rewritten:", StringComparison.OrdinalIgnoreCase))
            rewritten = rewritten["Rewritten:".Length..];

        rewritten = rewritten.Trim().Trim('"', '\'', '`').Trim();

        // Guard against the model answering instead of rewriting, or returning junk.
        if (rewritten.Length < 5 ||
            rewritten.Length > Math.Max(200, question.Length * 3) ||
            rewritten.StartsWith('{') ||
            rewritten.StartsWith('#'))
        {
            _logger.LogInformation("Rejected rewrite '{Rewrite}'; using the original question.", rewritten);
            return question;
        }

        if (HasDrifted(question, rewritten))
        {
            _logger.LogInformation(
                "Rejected rewrite '{Rewrite}' for '{Original}': it shares no key terms with the question (topic drift).",
                rewritten,
                question);

            return question;
        }

        _logger.LogInformation("Rewrote '{Original}' -> '{Rewritten}'.", question, rewritten);

        return rewritten;
    }

    /// <summary>
    /// Multi-query expansion: asks the LLM for several differently-worded versions of the
    /// question in ONE call. Each version is searched and all result lists are fused with
    /// RRF, so a chunk that matches any phrasing can surface. Variants that are junk or
    /// drift off-topic are dropped; returns an empty list on failure (original only).
    /// </summary>
    public async Task<List<string>> GenerateQueryVariantsAsync(
        string question,
        int count,
        CancellationToken cancellationToken = default)
    {
        count = Math.Clamp(count, 1, 5);

        var prompt = $$"""
            You generate search queries for a company policy document search system.

            Write {{count}} different versions of the user's question. Each version must
            ask for the same information but use different words, so that together they
            match how a policy document might phrase the answer.

            Rules:
            1. Keep the exact intent and subject of the question. Never change the topic.
            2. Use formal policy terms and synonyms (e.g. "boss" -> "manager",
               "app is down" -> "system is unavailable", "pen drive" -> "USB storage device").
            3. Expand abbreviations (e.g. "wfh" -> "work from home", "2fa" -> "multi-factor authentication").
            4. Do not answer the question and do not add new facts.
            5. Output exactly {{count}} lines, one question per line, with no numbering or extra text.

            Question: {{question}}
            """;

        string response;

        try
        {
            response = await _chatCompletionService.GenerateCompletionAsync(
                prompt,
                CompletionOptions.Text(maxTokens: 60 * count),
                cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Multi-query generation failed; using the original question only.");
            return [];
        }

        var variants = new List<string>();

        foreach (var line in response.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Strip list markers the model adds despite instructions: "1.", "2)", "-", "*".
            var candidate = line.TrimStart('-', '*', '•', ' ');
            var markerEnd = 0;

            while (markerEnd < candidate.Length && char.IsDigit(candidate[markerEnd]))
                markerEnd++;

            if (markerEnd > 0 && markerEnd < candidate.Length && candidate[markerEnd] is '.' or ')' or ':')
                candidate = candidate[(markerEnd + 1)..];

            var cleaned = Validate(question, candidate);

            if (cleaned != null &&
                !string.Equals(cleaned, question.Trim(), StringComparison.OrdinalIgnoreCase) &&
                !variants.Contains(cleaned, StringComparer.OrdinalIgnoreCase))
            {
                variants.Add(cleaned);
            }

            if (variants.Count == count)
                break;
        }

        _logger.LogInformation(
            "Multi-query for '{Question}': {Variants}",
            question,
            variants.Count == 0 ? "(none accepted)" : string.Join(" | ", variants));

        return variants;
    }

    /// <summary>Cleans one generated query; null when it is junk or has drifted off-topic.</summary>
    private string? Validate(string question, string candidate)
    {
        var cleaned = candidate.Trim().Trim('"', '\'', '`').Trim();

        if (cleaned.StartsWith("Rewritten:", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned["Rewritten:".Length..].Trim();

        if (cleaned.Length < 5 ||
            cleaned.Length > Math.Max(200, question.Length * 3) ||
            cleaned.StartsWith('{') ||
            cleaned.StartsWith('#') ||
            cleaned.EndsWith(':'))
        {
            _logger.LogDebug("Rejected query '{Query}' (format).", cleaned);
            return null;
        }

        if (HasDrifted(question, cleaned))
        {
            _logger.LogInformation(
                "Rejected query '{Query}' for '{Original}': it shares no key terms with the question (topic drift).",
                cleaned,
                question);

            return null;
        }

        return cleaned;
    }

    /// <summary>
    /// Small models sometimes replace the question with one of the prompt's examples
    /// ("learn Python?" -> "submit a leave request?"), which then matches documents it
    /// has nothing to do with. A question with 2+ key terms must keep at least one of
    /// them. One-term questions ("wfh?") are exempt: expanding them is the point.
    /// </summary>
    internal static bool HasDrifted(string question, string rewritten)
    {
        var originalTerms = TextTokenizer.QueryTerms(question);

        if (originalTerms.Count < 2)
            return false;

        var rewrittenTerms = TextTokenizer.QueryTerms(rewritten);

        // Prefix match tolerates inflections ("submit" / "submitting").
        static bool Similar(string a, string b) =>
            a == b || (a.Length >= 5 && b.Length >= 5 && string.CompareOrdinal(a, 0, b, 0, 5) == 0);

        return !originalTerms.Any(o => rewrittenTerms.Any(r => Similar(o, r)));
    }
}
