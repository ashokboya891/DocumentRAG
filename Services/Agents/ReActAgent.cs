using System.Text;
using System.Text.Json;
using DocumentRAG.Models.Options;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// 7.2 ReAct = REason + ACT, in a loop:
///   Thought -> Action -> Observation -> Thought -> ... -> finish
/// Written by hand, without a framework, so every step is visible.
/// </summary>
public class ReActAgent
{
    private readonly AgentLlm _llm;
    private readonly AgentToolbox _tools;
    private readonly AgentWriter _writer;
    private readonly AgentRun _run;
    private readonly AgentOptions _options;

    public ReActAgent(AgentLlm llm, AgentToolbox tools, AgentWriter writer, AgentRun run, IOptions<AgentOptions> options)
    {
        _llm = llm;
        _tools = tools;
        _writer = writer;
        _run = run;
        _options = options.Value;
    }

    /// <summary>The JSON the LLM must reply with in every round.</summary>
    private class Turn
    {
        public string Thought { get; set; } = "";
        public string Action { get; set; } = "";
        public JsonElement Arguments { get; set; }
    }

    public async Task<AgentResult> RunAsync(string question, CancellationToken ct)
    {
        using var span = _run.StartSpan("ReActAgent");

        _run.Question = question;

        // The notebook is everything done so far. The LLM remembers nothing by itself,
        // so the whole notebook is sent to it again in every round.
        var notebook = new StringBuilder();

        // Steps already taken, to notice when the model goes in circles.
        var alreadyDone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The model's latest conclusion, handed to the writer as a draft to check (not as a fact).
        var lastThought = "";

        var systemPrompt = $$$"""
            You solve a question step by step. In each step you think, then use ONE tool. Tools:
            {{{_tools.Describe()}}}
            - finish: use it when the observations contain everything needed to answer.
            Rules: first search for any company rule or amount. Use calculate for arithmetic.
            Use one fact per search, with the key words of that part of the question.
            Look up only what the question asks; never add questions of your own.
            Never repeat a step. Never invent numbers.
            Reply with JSON only:
            {"thought": "<one sentence>", "action": "<tool name or finish>", "arguments": {"<parameter>": "<value>"}}
            """;

        for (var round = 1; round <= _options.MaxSteps; round++)
        {
            // ---- 1. REASON: ask the LLM what to do next ----
            var stepsSoFar = "(none)";

            if (notebook.Length > 0)
            {
                stepsSoFar = notebook.ToString();
            }

            var userPrompt = $"Question: {question}\n\nSteps so far:\n{stepsSoFar}\n\nNext step:";

            Turn? turn;

            try
            {
                turn = await _llm.JsonAsync<Turn>(systemPrompt, userPrompt, ct);
            }
            catch (AgentBudgetExceededException ex)
            {
                _run.Step("stop", ex.Message);
                break;
            }

            if (turn == null || string.IsNullOrWhiteSpace(turn.Action))
            {
                _run.Step("thought", "The model's reply was not valid JSON; asking again");
                continue;
            }

            _run.Step("thought", turn.Thought);
            lastThought = turn.Thought;

            // ---- 2. Does it want to stop? ----
            var wantsToFinish = AgentToolbox.CleanName(turn.Action).Equals("finish", StringComparison.OrdinalIgnoreCase);

            if (wantsToFinish && notebook.Length > 0)
            {
                break; // it has looked something up, so it may stop
            }

            var action = turn.Action;
            var arguments = _tools.ReadArguments(action, turn.Arguments);

            if (wantsToFinish)
            {
                // It wants to answer without having looked anything up. Not allowed: look first.
                _run.Step("guard", "Tried to finish without using a tool; searching instead");
                action = AgentTools.Search;
                arguments = new Dictionary<string, object?>();
                arguments["query"] = question;
            }

            // ---- 3. Is it repeating itself? ----
            var stepKey = $"{AgentToolbox.CleanName(action)}({string.Join(",", arguments.Values)})";

            if (!alreadyDone.Add(stepKey))
            {
                // A model that repeats a step is stuck: it would only get the same result again.
                _run.Step("stop", $"Repeated {stepKey}");
                break;
            }

            // ---- 4. ACT: our code runs the tool ----
            var observation = await _tools.InvokeAsync(action, arguments, ct);

            // ---- 5. OBSERVE: write the result in the notebook for the next round ----
            notebook.AppendLine($"Thought: {turn.Thought}");
            notebook.AppendLine($"Action: {stepKey}");
            notebook.AppendLine($"Observation: {observation}");
            notebook.AppendLine();
        }

        // Write the final answer from the evidence the tools collected.
        // The draft is only a hint. A thought with a number no tool found (e.g. an invented exchange
        // rate, "4920 INR") is dropped: the writer would repeat it and the guard would block everything.
        var draft = lastThought;
        var inventedNumbers = AgentGuard.UnsupportedNumbers(draft, question, _run.Evidence, _run.Known);

        if (draft.Length > 0 && inventedNumbers.Count > 0)
        {
            _run.Step("draft", $"Not used: {string.Join(", ", inventedNumbers)} came from no tool", draft);
            draft = "";
        }

        var answer = await _writer.WriteAsync(question, _run.Evidence, ct, draft);
        return _run.Finish("7.2 ReAct", answer);
    }
}
