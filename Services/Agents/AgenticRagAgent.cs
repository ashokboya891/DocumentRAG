using DocumentRAG.Models.Options;
using DocumentRAG.Services.SemanticKernel;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// 7.7 Agentic RAG: search, CHECK the result, reword and retry, answer, CHECK the answer.
/// The same flowchart as the LangGraph service, written in plain C#.
/// </summary>
public class AgenticRagAgent
{
    private const string Topic = "7.7 Agentic RAG";

    private readonly AgentLlm _llm;
    private readonly AgentToolbox _tools;
    private readonly AgentWriter _writer;
    private readonly PassageGrader _grader;
    private readonly AgentRun _run;
    private readonly AgentOptions _options;

    public AgenticRagAgent(
        AgentLlm llm,
        AgentToolbox tools,
        AgentWriter writer,
        PassageGrader grader,
        AgentRun run,
        IOptions<AgentOptions> options)
    {
        _llm = llm;
        _tools = tools;
        _writer = writer;
        _grader = grader;
        _run = run;
        _options = options.Value;
    }

    private class Route
    {
        public string Type { get; set; } = "";
    }

    private class Check
    {
        public bool Supported { get; set; } = true;
    }

    private class Rewrite
    {
        public string Query { get; set; } = "";
    }

    public async Task<AgentResult> RunAsync(string question, CancellationToken ct)
    {
        // This agent grades and rewrites by itself (visibly), so the search tool must not.
        _run.SearchChecksResults = false;

        // ---- 1. ROUTE: company question or general knowledge? ----
        var route = await _llm.JsonAsync<Route>(
            """
            Decide who answers the question.
            - "company": work rules, leave, pay, dress code, expenses, business trips, work devices, security, remote work, office
            - "general": public knowledge or private life, unrelated to the company
            If unsure choose "company". Reply with JSON only: {"type": "company" or "general"}
            """,
            $"Question: {question}",
            ct,
            30);

        if (route != null && route.Type.Trim().Equals("general", StringComparison.OrdinalIgnoreCase))
        {
            _run.Step("route", "general knowledge, no search");

            var general = await _llm.TextAsync("Answer in at most 4 sentences.", question, ct, 250);
            return _run.Finish(Topic, general + " (General knowledge, not from the company documents.)");
        }

        _run.Step("route", "company documents");

        // ---- 2. SEARCH, GRADE, and REWRITE until something relevant is found ----
        var query = question;
        var tried = new List<string>();
        var attempt = 0;

        while (true)
        {
            tried.Add(query);

            var passages = await _tools.SearchAsync(query, ct);

            var relevant = false;

            if (!AgentToolbox.IsFailure(passages))
            {
                relevant = await _grader.IsRelevantAsync(question, query, passages, ct);
            }

            if (relevant)
            {
                // ---- 3. ANSWER, then CHECK the answer ----
                var answer = await _writer.WriteAsync(question, passages, ct);

                if (answer != PromptTemplates.NotFoundAnswer)
                {
                    answer = await CheckAsync(answer, passages, ct);
                }

                return _run.Finish(Topic, answer, new { tried });
            }

            // Out of attempts.
            if (attempt >= _options.MaxRewrites)
            {
                break;
            }

            attempt++;

            // Reword the query and try again.
            var rewrite = await _llm.JsonAsync<Rewrite>(
                """
                Reword the search query using words a company policy document would use, at most 10 words.
                Keep the same topic. Spell out abbreviations.
                Reply with JSON only: {"query": "<new query>"}
                """,
                $"Question: {question}\nAlready tried without success: {string.Join(" | ", tried)}",
                ct,
                60);

            // Nothing new to try: more attempts cannot help.
            if (rewrite == null || string.IsNullOrWhiteSpace(rewrite.Query) || AlreadyTried(tried, rewrite.Query))
            {
                break;
            }

            query = rewrite.Query;
            _run.Step("rewrite", query);
        }

        _run.Step("give up", "Nothing relevant found, so not answering");
        return _run.Finish(Topic, PromptTemplates.NotFoundAnswer, new { tried });
    }

    /// <summary>Is the answer really supported by the passages? If not, it is blocked.</summary>
    private async Task<string> CheckAsync(string answer, string passages, CancellationToken ct)
    {
        // Nearly word for word from the passages: no opinion needed (the small model's is often wrong).
        var cleaned = AgentGuard.CleanAnswer(answer, int.MaxValue);

        if (PassageGrader.IsQuoteFrom(cleaned, passages))
        {
            _run.Step("check answer", "taken almost word for word from the passages");
            return answer;
        }

        var check = await _llm.JsonAsync<Check>(
            """
            Is every claim in the answer stated in the passages? Paraphrasing is fine. Ignore [n] numbers.
            First name a claim that is not in the passages (or "none"), then decide.
            Reply with JSON only: {"unsupportedClaim": "<claim or none>", "supported": true or false}
            """,
            $"Passages:\n{passages}\n\nAnswer: {answer}",
            ct,
            120);

        // An unreadable verdict is not an approval.
        var supported = check != null && check.Supported;

        if (supported)
        {
            _run.Step("check answer", "supported by the passages", answer);
            return answer;
        }

        _run.Step("check answer", "NOT supported, blocked", answer);
        return PromptTemplates.NotFoundAnswer;
    }

    private static bool AlreadyTried(List<string> tried, string query)
    {
        foreach (var previous in tried)
        {
            if (string.Equals(previous, query, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
