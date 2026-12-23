namespace DocumentRAG.Services.Agents;

/// <summary>
/// 7.3 Planning and reasoning (plan-and-execute):
///   1. write the whole to-do list FIRST
///   2. do each item
///   3. re-plan the items that found nothing, once
///   4. calculate, if the question needs it
///   5. combine everything into one answer
/// ReAct decides one step at a time; this agent thinks ahead.
/// </summary>
public class PlanningAgent
{
    private const int MaxPlanSteps = 4;

    private readonly AgentLlm _llm;
    private readonly AgentToolbox _tools;
    private readonly AgentWriter _writer;
    private readonly AgentRun _run;

    public PlanningAgent(AgentLlm llm, AgentToolbox tools, AgentWriter writer, AgentRun run)
    {
        _llm = llm;
        _tools = tools;
        _writer = writer;
        _run = run;
    }

    private class Plan
    {
        public List<string>? Searches { get; set; }
    }

    private class Sum
    {
        public bool Needed { get; set; }
        public string Expression { get; set; } = "";
    }

    public async Task<AgentResult> RunAsync(string question, CancellationToken ct)
    {
        using var span = _run.StartSpan("PlanningAgent");

        // 1. PLAN
        var plan = await PlanAsync($"Question: {question}", ct);

        if (plan.Count == 0)
        {
            plan.Add(question); // no usable plan: the simplest plan is the question itself
        }

        _run.Step("plan", string.Join(" | ", plan));

        // 2. EXECUTE every item, and remember which ones found nothing.
        var failed = new List<string>();

        foreach (var query in plan)
        {
            var result = await _tools.SearchAsync(query, ct);

            if (AgentToolbox.IsFailure(result))
            {
                failed.Add(query);
            }
        }

        // 3. RE-PLAN the failed items once, with different words.
        if (failed.Count > 0)
        {
            var retryPrompt = $"Question: {question}\nThese searches found nothing, use different words: {string.Join(" | ", failed)}";
            var newIdeas = await PlanAsync(retryPrompt, ct);

            // Keep only queries we have not tried yet, at most one per failed item.
            var retry = new List<string>();

            foreach (var idea in newIdeas)
            {
                if (retry.Count >= failed.Count)
                {
                    break;
                }

                if (!ContainsIgnoreCase(plan, idea) && !ContainsIgnoreCase(retry, idea))
                {
                    retry.Add(idea);
                }
            }

            if (retry.Count == 0)
            {
                _run.Step("re-plan", "No new ideas");
            }
            else
            {
                _run.Step("re-plan", string.Join(" | ", retry));
            }

            foreach (var query in retry)
            {
                await _tools.SearchAsync(query, ct);
            }
        }

        // 4. REASON: does the question need arithmetic?
        if (_run.Evidence.Length > 0)
        {
            await CalculateIfNeededAsync(question, ct);
        }

        // 5. Combine everything the tools found into one answer.
        var answer = await _writer.WriteAsync(question, _run.Evidence, ct);
        return _run.Finish("7.3 Planning", answer, new { plan });
    }

    /// <summary>Asks the LLM for a list of searches. Returns at most 4, without duplicates.</summary>
    private async Task<List<string>> PlanAsync(string prompt, CancellationToken ct)
    {
        var plan = await _llm.JsonAsync<Plan>(
            """
            You plan searches in the company policy documents. Split the question into its separate
            parts and write one complete short question per part, keeping the user's own words. Use one
            entry when the question has one part. Do not add topics that were not asked about. Do not answer.
            Reply with JSON only: {"searches": ["<question>", "<question>"]}
            """,
            prompt,
            ct);

        var result = new List<string>();

        if (plan == null || plan.Searches == null)
        {
            return result;
        }

        foreach (var search in plan.Searches)
        {
            if (result.Count >= MaxPlanSteps)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(search))
            {
                continue;
            }

            if (!ContainsIgnoreCase(result, search))
            {
                result.Add(search);
            }
        }

        return result;
    }

    private async Task CalculateIfNeededAsync(string question, CancellationToken ct)
    {
        // Arithmetic needs at least one number from the user ("I drove 150 km").
        var questionHasNumber = false;

        foreach (var character in question)
        {
            if (char.IsAsciiDigit(character))
            {
                questionHasNumber = true;
                break;
            }
        }

        if (!questionHasNumber)
        {
            return;
        }

        var sum = await _llm.JsonAsync<Sum>(
            """
            Decide if the question asks for an amount that must be calculated from its own numbers and
            a rate in the facts. If yes, write the arithmetic with digits only, using numbers copied from
            the question and the facts. Do not solve it.
            Reply with JSON only: {"needed": true or false, "expression": "<digits and + - * / only>"}
            """,
            $"Facts:\n{_run.Evidence}\n\nQuestion: {question}",
            ct,
            120);

        if (sum == null || !sum.Needed || string.IsNullOrWhiteSpace(sum.Expression))
        {
            return;
        }

        // From here on the toolbox rejects numbers that are in neither the question nor the facts.
        _run.Question = question;

        var arguments = new Dictionary<string, object?>();
        arguments["expression"] = sum.Expression;

        await _tools.InvokeAsync("calculate", arguments, ct);
    }

    private static bool ContainsIgnoreCase(List<string> list, string value)
    {
        foreach (var item in list)
        {
            if (string.Equals(item, value, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
