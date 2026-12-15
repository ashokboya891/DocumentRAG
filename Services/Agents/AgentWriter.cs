using DocumentRAG.Services.SemanticKernel;

namespace DocumentRAG.Services.Agents;

/// <summary>Turns what the tools found into the final answer. Shared by every hand-written agent.</summary>
public class AgentWriter
{
    private const string System = $"""
        You answer an employee's question using ONLY the facts you are given.
        - Keep citations like [1] next to the facts they support.
        - Use numbers exactly as written in the facts. Do not calculate; a fact like "2 * 3 = 6" is already calculated.
        - A general rule covers the specific case it is about. Example: a city outside India (London, Dubai)
          falls under the "international travel" rule. Then answer with that rule and say which rule you used.
        - A researcher's draft may be given. It is NOT a fact: keep it only if the facts support it, fix it if not.
        - If only part of the question is covered, answer that part and say what is missing.
        - If the facts do not answer the question at all, reply exactly:
          "{PromptTemplates.NotFoundAnswer}"
        - At most 5 sentences.
        """;

    private readonly AgentLlm _llm;
    private readonly AgentRun _run;

    public AgentWriter(AgentLlm llm, AgentRun run)
    {
        _llm = llm;
        _run = run;
    }

    /// <param name="draft">
    /// Optional: the agent's own conclusion (e.g. ReAct's last thought). A small model alone often misses that
    /// a general rule ("international travel") covers the case asked about ("London"); seeing the draft, it
    /// checks the link instead of having to find it. The draft is never evidence: the guard below still
    /// checks every number against the facts only.
    /// </param>
    public async Task<string> WriteAsync(string question, string facts, CancellationToken ct, string? draft = null)
    {
        // No facts, no answer. Not asking the model is the safest way to stop it inventing one.
        if (string.IsNullOrWhiteSpace(facts))
        {
            _run.Step("answer", "No facts were found, so the model was not asked to answer");
            return PromptTemplates.NotFoundAnswer;
        }

        var prompt = $"Facts:\n{facts}\n\nQuestion: {question}\n\nAnswer:";

        if (!string.IsNullOrWhiteSpace(draft))
        {
            prompt = $"Facts:\n{facts}\n\nResearcher's draft: {draft}\n\nQuestion: {question}\n\nAnswer:";
        }

        var answer = await _llm.TextAsync(System, prompt, ct);

        // Say what the writer saw, so a wrong answer can be traced to its input.
        var factWords = facts.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var detail = $"Wrote the answer from the facts ({factWords} words)";

        if (!string.IsNullOrWhiteSpace(draft))
        {
            detail = $"Wrote the answer from the facts ({factWords} words), checking the draft: {draft}";
        }

        _run.Step("answer", detail, answer);

        // A number that is not in the facts or the question blocks the answer.
        return _run.Guard(answer, question, facts);
    }
}
