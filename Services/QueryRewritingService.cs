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
