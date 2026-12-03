using System.Text.RegularExpressions;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// Answers "do these passages answer the question?". The model must quote its proof,
/// and code checks that the quote really is in the passages.
/// </summary>
public class PassageGrader
{
    private static readonly Regex Word = new Regex(@"[\p{L}\d]+");

    private readonly AgentLlm _llm;
    private readonly AgentRun _run;

    public PassageGrader(AgentLlm llm, AgentRun run)
    {
        _llm = llm;
        _run = run;
    }

    private class Grade
    {
        // Evidence comes first in the JSON: the model has to look before it judges.
        public string Evidence { get; set; } = "";
        public bool Relevant { get; set; }
    }

    public async Task<bool> IsRelevantAsync(string question, string query, string passages, CancellationToken ct)
    {
        var grade = await _llm.JsonAsync<Grade>(
            """
            Check whether the passages contain information that answers the question. Read EVERY sentence.
            First copy the one sentence that answers it, word for word (or write "none"), then decide.
            A passage about a different topic is not relevant, even if it shares some words.
            Reply with JSON only: {"evidence": "<copied sentence or none>", "relevant": true or false}
            """,
            $"Question: {question}\n(Search query: {query})\n\nPassages:\n{passages}",
            ct,
            200);

        // Relevant only when the model says so AND its quote really exists.
        var relevant = false;

        if (grade != null && grade.Relevant && IsQuoteFrom(grade.Evidence, passages))
        {
            relevant = true;
        }

        string verdict;

        if (relevant)
        {
            verdict = "relevant";
        }
        else
        {
            verdict = "not relevant";
        }

        _run.Step("grade", verdict, grade?.Evidence);
        return relevant;
    }

    /// <summary>True when at least 80% of the quote's words are in the passages (allows small copying slips).</summary>
    public static bool IsQuoteFrom(string? quote, string passages)
    {
        var quoteWords = Words(quote ?? "");

        // "none", "yes" and similar are not a quote.
        if (quoteWords.Count < 3)
        {
            return false;
        }

        var passageWords = new HashSet<string>(Words(passages));
        var found = 0;

        foreach (var word in quoteWords)
        {
            if (passageWords.Contains(word))
            {
                found++;
            }
        }

        return found >= quoteWords.Count * 0.8;
    }

    private static List<string> Words(string text)
    {
        var words = new List<string>();

        foreach (Match match in Word.Matches(text.ToLowerInvariant()))
        {
            words.Add(match.Value);
        }

        return words;
    }
}
