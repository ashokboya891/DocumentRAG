using System.ComponentModel;
using System.Globalization;
using System.Text;
using DocumentRAG.Models;
using DocumentRAG.Services.Interfaces;
using DocumentRAG.Services.SemanticKernel;
using Microsoft.Extensions.AI;

namespace DocumentRAG.Services.Agents;

/// <summary>Anything that can hand the agents a list of tools (the real tools, or fakes in tests).</summary>
public interface IAgentToolSource
{
    IReadOnlyList<AIFunction> Functions { get; }
}

/// <summary>
/// What the agents can DO. Same idea as a Semantic Kernel plugin, but built with
/// Microsoft.Extensions.AI (AIFunction), the format Microsoft Agent Framework uses.
/// Think of each method as a repository method with a description for the LLM.
/// </summary>
public class AgentTools : IAgentToolSource
{
    public const string Search = "search_documents";
    public const string SubmitRequest = "submit_request";

    /// <summary>Uncovered topics score below 0.001 on the Cross-Encoder, so this is far above the noise.</summary>
    private const float StrongRerankScore = 0.3f;

    private readonly RetrievalPipeline _pipeline;
    private readonly IQdrantService _qdrant;
    private readonly AgentTrace _trace;
    private readonly ApprovalStore _approvals;
    private readonly AgentRun _run;
    private readonly PassageGrader _grader;

    // Remembered during one request, so the same check is not paid for twice.
    private readonly HashSet<string> _graded = new HashSet<string>();
    private readonly HashSet<string> _rewritten = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public AgentTools(
        RetrievalPipeline pipeline,
        IQdrantService qdrant,
        AgentTrace trace,
        ApprovalStore approvals,
        AgentRun run,
        PassageGrader grader)
    {
        _pipeline = pipeline;
        _qdrant = qdrant;
        _trace = trace;
        _approvals = approvals;
        _run = run;
        _grader = grader;

        // AIFunctionFactory reads the method's [Description] attributes and parameters,
        // so the LLM can be told what each tool does and what to send it.
        var functions = new List<AIFunction>();
        functions.Add(AIFunctionFactory.Create(SearchAsync, Search));
        functions.Add(AIFunctionFactory.Create(ListDocumentsAsync, "list_documents"));
        functions.Add(AIFunctionFactory.Create(Calculate, "calculate"));
        functions.Add(AIFunctionFactory.Create(GetDate, "get_date"));
        functions.Add(AIFunctionFactory.Create(Submit, SubmitRequest));

        Functions = functions;
    }

    public IReadOnlyList<AIFunction> Functions { get; }

    [Description("Searches the company policy documents (HR, leave, remote work, IT security, travel, expenses). Returns passages numbered like [1].")]
    public async Task<string> SearchAsync(
        [Description("Short search query, e.g. 'mileage reimbursement rate personal car'")] string query,
        CancellationToken cancellationToken = default)
    {
        // Attempt 1: the agent's own query, without an LLM rewrite (fast).
        var chunks = await FindAsync(query, false, cancellationToken);

        // Attempt 2: the user's own words through the query rewriter, once.
        // Agents write short queries ("mileage rate") for things the documents word differently.
        if (chunks == null && _run.SearchChecksResults)
        {
            var question = query;

            if (_run.Question.Length > 0)
            {
                question = _run.Question;
            }

            var firstTimeForThisQuestion = _rewritten.Add(question);

            if (firstTimeForThisQuestion)
            {
                _run.SpendLlmCall(); // the rewriter is an LLM call too
                _run.Step("search again", question);
                chunks = await FindAsync(question, true, cancellationToken);
            }
        }

        if (chunks == null)
        {
            return DocumentSearchPlugin.NothingFound;
        }

        // Number the passages, so the answer can cite them as [1], [2]...
        var text = new StringBuilder();

        foreach (var chunk in chunks)
        {
            var citation = _trace.AddSource(chunk);

            text.AppendLine($"[{citation}] ({chunk.FileName})");
            text.AppendLine(chunk.Text.Trim());
            text.AppendLine();
        }

        return text.ToString().Trim();
    }

    /// <summary>Runs the RAG pipeline. Returns null when nothing trustworthy was found.</summary>
    private async Task<List<RetrievedChunk>?> FindAsync(string query, bool rewrite, CancellationToken ct)
    {
        // Child chunks instead of parents: an agent collects several results and the context window is small.
        var settings = new RetrievalSettings
        {
            EnableQueryRewriting = rewrite,
            MultiQueryCount = 0,
            UseParentContext = false
        };

        var result = await _pipeline.RunAsync(query, settings, ct);

        if (result.Context.Count == 0)
        {
            return null;
        }

        // Agentic RAG grades everything itself, so here we return the passages as they are.
        if (!_run.SearchChecksResults)
        {
            return result.Context;
        }

        // A strong Cross-Encoder score needs no second opinion.
        if (result.Rerank.AppliedMode == RerankingModes.CrossEncoder)
        {
            foreach (var chunk in result.SelectedChunks)
            {
                if (chunk.RerankScore >= StrongRerankScore)
                {
                    return result.Context;
                }
            }
        }

        // A doubtful match: shown unrelated passages, a small model invents an answer. Check first.
        var passageTexts = new List<string>();

        foreach (var chunk in result.Context)
        {
            passageTexts.Add(chunk.Text.Trim());
        }

        var passages = string.Join("\n\n", passageTexts);

        // The same passages for the same search would only get the same verdict.
        if (!_graded.Add(query + passages))
        {
            return null;
        }

        // Judge the passages against what was SEARCHED, not the user's whole question.
        // Against the whole question, "exchange rate USD INR" was "proved" by the sentence
        // "international travel must be requested 14 days before departure" (score 0.91),
        // because the question also asked about "days before departure".
        var questionForGrader = query;

        var relevant = await _grader.IsRelevantAsync(questionForGrader, result.Retrieval.SearchQuery, passages, ct);

        if (relevant)
        {
            return KeepProvenChunks(result.Context);
        }

        return null;
    }

    /// <summary>
    /// Keeps only the chunks that contain the grader's proof sentence.
    /// Unrelated chunks are noise: with them, a 3B writer answered "not found" although the proof
    /// ("For international travel the limit is USD 200 per night") was right there.
    /// </summary>
    private List<RetrievedChunk> KeepProvenChunks(List<RetrievedChunk> chunks)
    {
        var proof = _grader.LastProof;

        if (string.IsNullOrWhiteSpace(proof))
        {
            return chunks;
        }

        var proven = new List<RetrievedChunk>();

        foreach (var chunk in chunks)
        {
            if (PassageGrader.IsQuoteFrom(proof, chunk.Text))
            {
                proven.Add(chunk);
            }
        }

        // The proof was checked against all chunks together; if no single chunk holds it, keep them all.
        if (proven.Count == 0)
        {
            return chunks;
        }

        if (proven.Count < chunks.Count)
        {
            // Name the dropped chunks, so a lost fact can be traced.
            var dropped = new List<string>();

            foreach (var chunk in chunks)
            {
                if (!proven.Contains(chunk))
                {
                    dropped.Add($"{chunk.FileName} chunk {chunk.ChunkIndex}");
                }
            }

            _run.Step("filter", $"Kept {proven.Count} of {chunks.Count} passages: the ones that contain the proof", "Dropped: " + string.Join("; ", dropped));
        }

        return proven;
    }

    [Description("Lists the names of the uploaded policy documents.")]
    public async Task<string> ListDocumentsAsync(CancellationToken cancellationToken = default)
    {
        var chunks = await _qdrant.GetAllChunksAsync(cancellationToken);

        // Every chunk carries its file name; keep each name once.
        var files = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var chunk in chunks)
        {
            files.Add(chunk.FileName);
        }

        if (files.Count == 0)
        {
            return "No documents have been uploaded.";
        }

        return string.Join("\n", files);
    }

    [Description("Does arithmetic exactly. Always use it instead of calculating yourself.")]
    public static string Calculate(
        [Description("Numbers with + - * / and parentheses, e.g. '3 * 250'")] string expression)
    {
        var value = Calculator.Evaluate(expression);
        var valueText = value.ToString("0.####", CultureInfo.InvariantCulture);

        // "12*150 = 1800" instead of only "1800", so the answer step knows what was calculated.
        return $"{expression} = {valueText}";
    }

    [Description("Returns the date a number of days from today. Use 0 for today.")]
    public static string GetDate(
        [Description("Days from today; negative for the past")] int daysFromToday)
    {
        // The result names what it is ("Today is ..."): a bare "Wednesday, 2026-12-16" made the
        // literal 3B writer answer "not found" to "What is today's date?" (the fact never says "today").
        var today = DateTime.Today.ToString("dddd, yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (daysFromToday == 0)
        {
            return $"Today is {today}.";
        }

        var date = DateTime.Today.AddDays(daysFromToday).ToString("dddd, yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (daysFromToday > 0)
        {
            return $"Today is {today}. The date {daysFromToday} days from today is {date}.";
        }

        return $"Today is {today}. The date {-daysFromToday} days ago was {date}.";
    }

    [Description("Prepares a request (leave, travel, IT...) for the user. It is NOT submitted until a person approves it.")]
    public string Submit(
        [Description("leave, travel, expense or it")] string type,
        [Description("What is requested, including dates or amounts the user gave")] string details)
    {
        var action = _approvals.Propose(type, details);
        return $"Request {action.Id} is WAITING FOR HUMAN APPROVAL. It has not been submitted.";
    }
}
