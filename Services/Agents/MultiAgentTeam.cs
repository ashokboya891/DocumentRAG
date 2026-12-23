using System.Text.Json;
using DocumentRAG.Services.SemanticKernel;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// 7.8 Multi-agent system: several small agents with one job each.
///   Supervisor -> specialists (HR / IT security / Travel) -> Writer -> Critic
/// It is the same LLM every time; only the instructions (the role) change.
/// </summary>
public class MultiAgentTeam
{
    private const string Topic = "7.8 Multi-agent";

    // The specialists the supervisor can choose from: key -> what they know.
    private static readonly Dictionary<string, string> Specialists = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "hr", "HR specialist (leave, attendance, working hours, remote work, joining, conduct, benefits)" },
        { "it", "IT security specialist (passwords, MFA, devices, USB, lost laptop, incidents)" },
        { "travel", "Travel and expense specialist (trips, hotels, flights, mileage, meals, receipts)" }
    };

    private readonly AgentLlm _llm;
    private readonly AgentToolbox _tools;
    private readonly AgentWriter _writer;
    private readonly AgentRun _run;

    public MultiAgentTeam(AgentLlm llm, AgentToolbox tools, AgentWriter writer, AgentRun run)
    {
        _llm = llm;
        _tools = tools;
        _writer = writer;
        _run = run;
    }

    public class Assignment
    {
        public string Agent { get; set; } = "";
        public string Question { get; set; } = "";
    }

    private class Review
    {
        public string Problem { get; set; } = "";
        public bool Approved { get; set; }
    }

    private class Report
    {
        public Report(string agent, string text)
        {
            Agent = agent;
            Text = text;
        }

        public string Agent { get; }
        public string Text { get; }
    }

    public async Task<AgentResult> RunAsync(string question, CancellationToken ct)
    {
        using var span = _run.StartSpan("MultiAgentTeam");

        // ---- 1. SUPERVISOR: split the question and hand out the parts ----
        var tasks = await SuperviseAsync(question, ct);

        var team = new List<string>();

        foreach (var task in tasks)
        {
            team.Add(task.Agent);
        }

        // ---- 2. SPECIALISTS: each one searches and answers only its own part ----
        var reports = new List<Report>();

        foreach (var task in tasks)
        {
            var passages = await _tools.SearchAsync(task.Question, ct);

            if (AgentToolbox.IsFailure(passages))
            {
                _run.Step($"{task.Agent} specialist", "Found nothing in the documents");
                continue;
            }

            var text = await _writer.WriteAsync(task.Question, passages, ct);
            _run.Step($"{task.Agent} specialist", task.Question, text);

            if (text != PromptTemplates.NotFoundAnswer)
            {
                reports.Add(new Report(task.Agent, text));
            }
        }

        if (reports.Count == 0)
        {
            return _run.Finish(Topic, PromptTemplates.NotFoundAnswer, new { team });
        }

        // One report needs no merging, so the writer and the critic stay out of it.
        if (reports.Count == 1)
        {
            return _run.Finish(Topic, reports[0].Text, new { team });
        }

        // ---- 3. WRITER: merge the reports into one answer ----
        var reportTexts = new List<string>();

        foreach (var report in reports)
        {
            reportTexts.Add($"From the {report.Agent} specialist:\n{report.Text}");
        }

        var facts = string.Join("\n\n", reportTexts);
        var draft = await _writer.WriteAsync(question, facts, ct);

        // ---- 4. CRITIC: check the merged answer against the reports ----
        var review = await _llm.JsonAsync<Review>(
            """
            You are a critic. Compare the draft with the reports. Approve it unless it adds something the
            reports do not say or leaves out a report. First describe the problem (or "none"), then decide.
            Reply with JSON only: {"problem": "<problem or none>", "approved": true or false}
            """,
            $"Question: {question}\n\nReports:\n{facts}\n\nDraft:\n{draft}",
            ct,
            150);

        var approved = draft != PromptTemplates.NotFoundAnswer && review != null && review.Approved;

        if (approved)
        {
            _run.Step("critic", "approved");
        }
        else
        {
            var problem = "no usable verdict";

            if (review != null)
            {
                problem = review.Problem;
            }

            _run.Step("critic", $"rejected: {problem}");

            // The specialists' own reports were already checked, so using them as they are is safe.
            _run.Step("supervisor", "Using the specialists' reports as they are");

            var plainReports = new List<string>();

            foreach (var report in reports)
            {
                plainReports.Add(report.Text);
            }

            draft = string.Join("\n\n", plainReports);
        }

        return _run.Finish(Topic, draft, new { team });
    }

    /// <summary>The supervisor: which specialist answers which part of the question (at most 3).</summary>
    private async Task<List<Assignment>> SuperviseAsync(string question, CancellationToken ct)
    {
        var specialistLines = new List<string>();

        foreach (var specialist in Specialists)
        {
            specialistLines.Add($"- {specialist.Key}: {specialist.Value}");
        }

        var systemPrompt = $$"""
            You are a supervisor. Give each part of the question to the right specialist:
            {{string.Join("\n", specialistLines)}}
            One task per part. Use ONE specialist when the question has one part.
            Do not add parts that were not asked. Keep the user's own words.
            Reply with JSON only: {"tasks": [{"agent": "hr|it|travel", "question": "<that part of the question>"}]}
            """;

        var planJson = await _llm.JsonTextAsync(systemPrompt, $"Question: {question}", ct, 250);

        // Keep only tasks for specialists that exist, with a real question.
        var tasks = new List<Assignment>();

        foreach (var task in ReadTasks(planJson))
        {
            if (tasks.Count >= 3)
            {
                break;
            }

            if (Specialists.ContainsKey(task.Agent))
            {
                tasks.Add(task);
            }
        }

        // No usable plan: give the whole question to HR.
        if (tasks.Count == 0)
        {
            tasks.Add(new Assignment { Agent = "hr", Question = question });
        }

        // One task = one specialist answers everything, so give it the user's WHOLE question.
        // The model's copy can be cut short ("mileage rate"), and a missing part is never noticed.
        if (tasks.Count == 1)
        {
            tasks[0].Question = question;
        }

        var taskLines = new List<string>();

        foreach (var task in tasks)
        {
            taskLines.Add($"{task.Agent}: {task.Question}");
        }

        _run.Step("supervisor", string.Join(" | ", taskLines));
        return tasks;
    }

    /// <summary>
    /// Reads every task in the supervisor's JSON. A 3B model sometimes writes the key twice:
    /// {"tasks": [hotel part], "tasks": [advance part]}. A normal JSON reader keeps only the LAST one,
    /// which silently dropped the hotel part. JsonDocument lists every property, so both are kept.
    /// </summary>
    public static List<Assignment> ReadTasks(string? json)
    {
        var tasks = new List<Assignment>();

        if (string.IsNullOrWhiteSpace(json))
        {
            return tasks;
        }

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return tasks;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return tasks;
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!property.Name.Equals("tasks", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (property.Value.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var item in property.Value.EnumerateArray())
                {
                    var agent = ReadText(item, "agent");
                    var part = ReadText(item, "question");

                    if (agent.Length > 0 && part.Length > 0)
                    {
                        tasks.Add(new Assignment { Agent = agent, Question = part });
                    }
                }
            }
        }

        return tasks;
    }

    private static string ReadText(JsonElement item, string name)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return "";
        }

        foreach (var property in item.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
            {
                return (property.Value.GetString() ?? "").Trim();
            }
        }

        return "";
    }
}
