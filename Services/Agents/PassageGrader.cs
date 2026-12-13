using System.Text.RegularExpressions;
using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// Answers "do these passages answer the question?". Three checks, all must pass:
/// 1. the LLM says "relevant" and quotes its proof sentence,
/// 2. code checks that the quote is REAL (it is in the passages),
/// 3. the Cross-Encoder checks that the quote is RIGHT (it is about the question).
/// </summary>
public class PassageGrader
{
    private static readonly Regex Word = new Regex(@"[\p{L}\d]+");

    private readonly AgentLlm _llm;
    private readonly AgentRun _run;
    private readonly ICrossEncoderService _crossEncoder;
    private readonly AgentOptions _options;

    public PassageGrader(AgentLlm llm, AgentRun run, ICrossEncoderService crossEncoder, IOptions<AgentOptions> options)
    {
        _llm = llm;
        _run = run;
        _crossEncoder = crossEncoder;
        _options = options.Value;
    }

    /// <summary>
    /// The proof sentence of the last "relevant" verdict, but only when ALL 3 checks passed
    /// (so the Cross-Encoder confirmed it). Null otherwise. The agent may quote it when
    /// its own written answer gets blocked.
    /// </summary>
    public string? LastProof { get; private set; }

    private class Grade
    {
        // Evidence comes first in the JSON: the model has to look before it judges.
        public string Evidence { get; set; } = "";
        public bool Relevant { get; set; }
    }

    public async Task<bool> IsRelevantAsync(string question, string query, string passages, CancellationToken ct)
    {
        // Forget the proof from an earlier search.
        LastProof = null;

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

        // Checks 1 and 2: the model says "relevant" AND its quote really exists.
        if (grade == null || !grade.Relevant || !IsQuoteFrom(grade.Evidence, passages))
        {
            _run.Step("grade", "not relevant", grade?.Evidence);
            return false;
        }

        // Check 3: is the quote really ABOUT the question?
        // A real sentence can still be the wrong one, e.g. "Is 2FA required?" proved by
        // "Expense claims must be submitted within 30 days" (it happened, with a 3B model).
        var score = await ProofScoreAsync(question, query, grade.Evidence, ct);

        if (score == null)
        {
            // The Cross-Encoder service is not running: keep the old behaviour (checks 1 and 2 only).
            _run.Step("grade", "relevant (Cross-Encoder unavailable, LLM verdict only)", grade.Evidence);
            return true;
        }

        var shownScore = score.Value.ToString("0.00");

        if (score.Value < _options.GraderMinScore)
        {
            _run.Step("grade", $"not relevant: the proof is not about the question (score {shownScore})", grade.Evidence);
            return false;
        }

        _run.Step("grade", $"relevant (proof score {shownScore})", grade.Evidence);
        LastProof = grade.Evidence; // real AND about the question: safe to quote
        return true;
    }

    /// <summary>
    /// How well the proof sentence answers the question, 0 to 1, from the Cross-Encoder.
    /// Scored against the question AND the search query, and the better score is kept:
    /// the model does not know "2FA" (0.00), but the rewritten query
    /// "multi-factor authentication" matches the policy sentence (1.00).
    /// Returns null when the Cross-Encoder cannot be reached.
    /// </summary>
    private async Task<double?> ProofScoreAsync(string question, string query, string proof, CancellationToken ct)
    {
        try
        {
            var best = await ScoreAsync(question, proof, ct);

            if (!string.IsNullOrWhiteSpace(query) && !string.Equals(query, question, StringComparison.OrdinalIgnoreCase))
            {
                var queryScore = await ScoreAsync(query, proof, ct);

                if (queryScore > best)
                {
                    best = queryScore;
                }
            }

            return best;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && (ex is HttpRequestException || ex is TaskCanceledException || ex is InvalidOperationException))
        {
            return null;
        }
    }

    private async Task<double> ScoreAsync(string text, string proof, CancellationToken ct)
    {
        var candidates = new List<RetrievedChunk>();
        candidates.Add(new RetrievedChunk { Text = proof });

        var scored = await _crossEncoder.RerankAsync(text, candidates, 1, ct);

        if (scored.Count == 0)
        {
            return 0;
        }

        return scored[0].RerankScore;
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
