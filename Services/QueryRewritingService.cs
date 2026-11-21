
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class QueryRewritingService : IQueryRewritingService
{
    private readonly IChatCompletionService _chatCompletionService;

    public QueryRewritingService(
        IChatCompletionService chatCompletionService)
    {
        _chatCompletionService = chatCompletionService;
    }

    public async Task<string> RewriteQueryAsync(string question)
    {

        var prompt = $$"""
    You are a query rewriting assistant for a document search system.

    Rewrite the user's question into ONE clear, standalone
    search question.

    Strict rules:
    1. Preserve the exact intent of the original question.
    2. Do not change what the user wants to know.
    3. Do not convert an action question into a consequences question.
    4. Do not answer the question.
    5. Do not add assumptions or new information.
    6. Return only one plain-text question.
    7. Do not return JSON, Markdown, headings, or explanations.

    Examples:

    Original: What if the attendance app is down?
    Rewritten: What should employees do if the attendance system is unavailable?

    Original: Who do I inform if I am late?
    Rewritten: Who should an employee notify when arriving late?

    Original: How to apply leave?
    Rewritten: How should employees submit a leave request?

    Original question:
    {{question}}

    Rewritten question:
    """;
        var rewrittenQuery =
            await _chatCompletionService.GenerateCompletionAsync(prompt);

        if (string.IsNullOrWhiteSpace(rewrittenQuery))
            return question;

        rewrittenQuery = rewrittenQuery.Trim();

        // Remove surrounding quotation marks.
        rewrittenQuery = rewrittenQuery.Trim('"', '\'');

        if (rewrittenQuery.StartsWith("{") ||
            rewrittenQuery.StartsWith("#"))
        {
            return question;
        }

        return rewrittenQuery;
    }
}
