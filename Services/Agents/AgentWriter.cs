using DocumentRAG.Services.SemanticKernel;

namespace DocumentRAG.Services.Agents;

/// <summary>Turns what the tools found into the final answer. Shared by every hand-written agent.</summary>
public class AgentWriter
{
    private const string System = $"""
        You answer an employee's question using ONLY the facts you are given.
        - Keep citations like [1] next to the facts they support.
        - Use numbers exactly as written in the facts. Do not calculate; a fact like "2 * 3 = 6" is already calculated.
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

    public async Task<string> WriteAsync(string question, string facts, CancellationToken ct)
    {
        // No facts, no answer. Not asking the model is the safest way to stop it inventing one.
        if (string.IsNullOrWhiteSpace(facts))
        {
            _run.Step("answer", "No facts were found, so the model was not asked to answer");
            return PromptTemplates.NotFoundAnswer;
        }

        var prompt = $"Facts:\n{facts}\n\nQuestion: {question}\n\nAnswer:";
        var answer = await _llm.TextAsync(System, prompt, ct);

        _run.Step("answer", "Wrote the answer from the facts", answer);

        // A number that is not in the facts or the question blocks the answer.
        return _run.Guard(answer, question, facts);
    }
}
