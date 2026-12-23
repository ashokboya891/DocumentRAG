using System.Collections.Concurrent;
using System.Threading.Channels;
using DocumentRAG.Models.Options;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.Agents;

/// <summary>One background run: its goal, status and result.</summary>
public class WorkflowRun
{
    public WorkflowRun(string goal)
    {
        Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        Goal = goal;
    }

    public string Id { get; }

    public string Goal { get; }

    /// <summary>Queued, Running, Completed, Cancelled, TimedOut or Failed.</summary>
    public string Status { get; set; } = "Queued";

    public string? Error { get; set; }

    public AgentResult? Result { get; set; }

    /// <summary>The diary: the final one when done, the live one while running.</summary>
    public IReadOnlyList<AgentStep> Progress
    {
        get
        {
            if (Result != null)
            {
                return Result.Steps;
            }

            if (Live != null)
            {
                return Live.Steps;
            }

            return new List<AgentStep>();
        }
    }

    internal AgentRun? Live { get; set; }

    internal CancellationTokenSource Cancellation { get; } = new CancellationTokenSource();
}

/// <summary>One finished task of the checklist.</summary>
public class FinishedTask
{
    public FinishedTask(string task, string finding)
    {
        Task = task;
        Finding = finding;
    }

    public string Task { get; }
    public string Finding { get; }
}

/// <summary>
/// 7.6 Autonomous agent: gets a GOAL instead of a question and works alone.
/// It makes a checklist, does each task, reviews what is missing, adds tasks,
/// and decides by itself when it is done.
/// CODE decides when it MUST stop: rounds, LLM budget, time, cancel, or no progress.
/// </summary>
public class AutonomousAgent
{
    private readonly AgentLlm _llm;
    private readonly AgentToolbox _tools;
    private readonly AgentWriter _writer;
    private readonly AgentRun _run;
    private readonly AgentOptions _options;

    public AutonomousAgent(AgentLlm llm, AgentToolbox tools, AgentWriter writer, AgentRun run, IOptions<AgentOptions> options)
    {
        _llm = llm;
        _tools = tools;
        _writer = writer;
        _run = run;
        _options = options.Value;
    }

    private class TaskList
    {
        public List<string>? Tasks { get; set; }
    }

    public async Task<AgentResult> RunAsync(string goal, CancellationToken ct)
    {
        using var span = _run.StartSpan("AutonomousAgent");

        var done = new List<FinishedTask>();

        // 1. Make the checklist.
        var firstTasks = await TasksAsync(
            "Break the goal into 2 to 4 separate questions that company policy documents can answer.",
            $"Goal: {goal}",
            ct);

        var todo = new Queue<string>(firstTasks);

        if (todo.Count == 0)
        {
            todo.Enqueue(goal);
        }

        _run.Step("checklist", string.Join(" | ", todo));

        try
        {
            // 2. Work through the checklist, within the step limit.
            while (todo.Count > 0 && done.Count < _options.MaxSteps)
            {
                ct.ThrowIfCancellationRequested(); // the user pressed cancel, or time is up

                var task = todo.Dequeue();
                var found = await _tools.SearchAsync(task, ct);

                string finding;

                if (AgentToolbox.IsFailure(found))
                {
                    finding = "Not covered by the documents.";
                }
                else
                {
                    finding = await _writer.WriteAsync(task, found, ct);
                }

                done.Add(new FinishedTask(task, finding));
                _run.Step("task done", task, finding);

                // Still work on the list, or out of steps: no review yet.
                if (todo.Count > 0 || done.Count >= _options.MaxSteps)
                {
                    continue;
                }

                // 3. REVIEW: the list is empty. Is anything still missing for the goal?
                var suggestions = await TasksAsync(
                    "Review the work. List at most 1 question that is still needed for the goal. " +
                    "Return an empty list when the goal is covered. Never repeat a finished task.",
                    $"Goal: {goal}\n\nFinished:\n{Report(done)}",
                    ct);

                var missing = FirstNewTask(suggestions, done);

                if (missing == null)
                {
                    _run.Step("review", "Goal covered, stopping");
                }
                else
                {
                    _run.Step("review", $"Still missing: {missing}");
                    todo.Enqueue(missing);
                }
            }
        }
        catch (AgentBudgetExceededException ex)
        {
            _run.Step("stop", ex.Message); // keep what was found so far
        }

        // 4. The report is put together by code, so writing it cannot lose or invent a finding.
        var extra = new { goal, notStarted = todo.ToArray() };
        return _run.Finish("7.6 Autonomous workflow", Report(done), extra);
    }

    /// <summary>The first suggestion that is not (almost) the same as a finished task, or null.</summary>
    private static string? FirstNewTask(List<string> suggestions, List<FinishedTask> done)
    {
        foreach (var suggestion in suggestions)
        {
            var alreadyDone = false;

            foreach (var finished in done)
            {
                if (Similar(finished.Task, suggestion))
                {
                    alreadyDone = true;
                    break;
                }
            }

            if (!alreadyDone)
            {
                return suggestion;
            }
        }

        return null;
    }

    private async Task<List<string>> TasksAsync(string instruction, string prompt, CancellationToken ct)
    {
        var list = await _llm.JsonAsync<TaskList>(
            instruction + "\nReply with JSON only: {\"tasks\": [\"<short question>\"]}",
            prompt,
            ct,
            200);

        var result = new List<string>();

        if (list == null || list.Tasks == null)
        {
            return result;
        }

        foreach (var task in list.Tasks)
        {
            if (result.Count >= 4)
            {
                break;
            }

            if (!string.IsNullOrWhiteSpace(task) && !result.Contains(task))
            {
                result.Add(task);
            }
        }

        return result;
    }

    private static string Report(List<FinishedTask> done)
    {
        var parts = new List<string>();

        foreach (var finished in done)
        {
            parts.Add($"- {finished.Task}\n  {finished.Finding}");
        }

        return string.Join("\n\n", parts);
    }

    /// <summary>
    /// The same question in other words (more than half of the words shared).
    /// Used to stop the model from going in circles.
    /// </summary>
    internal static bool Similar(string a, string b)
    {
        var first = LongWords(a);
        var second = LongWords(b);
        var smaller = Math.Min(first.Count, second.Count);

        if (smaller == 0)
        {
            return true;
        }

        var shared = 0;

        foreach (var word in first)
        {
            if (second.Contains(word))
            {
                shared++;
            }
        }

        return shared * 2 > smaller;
    }

    private static HashSet<string> LongWords(string text)
    {
        var words = new HashSet<string>();
        var separators = new[] { ' ', '?', ',', '.' };

        foreach (var word in text.ToLowerInvariant().Split(separators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Length > 3)
            {
                words.Add(word);
            }
        }

        return words;
    }
}

/// <summary>Holds the background runs and the waiting line. In memory: lost on restart.</summary>
public class WorkflowStore
{
    private const int MaxKept = 50;
    private const int MaxWaiting = 5;

    private readonly ConcurrentDictionary<string, WorkflowRun> _runs = new ConcurrentDictionary<string, WorkflowRun>();
    private readonly ConcurrentQueue<string> _order = new ConcurrentQueue<string>();
    private readonly Channel<WorkflowRun> _queue = Channel.CreateBounded<WorkflowRun>(MaxWaiting);

    public ChannelReader<WorkflowRun> Queue
    {
        get { return _queue.Reader; }
    }

    /// <summary>Adds a goal to the waiting line. Returns null when the line is full.</summary>
    public WorkflowRun? Start(string goal)
    {
        var run = new WorkflowRun(goal);
        _runs[run.Id] = run;

        if (!_queue.Writer.TryWrite(run))
        {
            _runs.TryRemove(run.Id, out _);
            return null;
        }

        _order.Enqueue(run.Id);

        // Forget the oldest runs, so memory does not grow forever.
        while (_order.Count > MaxKept)
        {
            if (_order.TryDequeue(out var oldest))
            {
                _runs.TryRemove(oldest, out _);
            }
        }

        return run;
    }

    public WorkflowRun? Get(string id)
    {
        if (_runs.TryGetValue(id, out var run))
        {
            return run;
        }

        return null;
    }

    /// <summary>Asks a waiting or running goal to stop. False when unknown or already finished.</summary>
    public bool Cancel(string id)
    {
        var run = Get(id);

        if (run == null)
        {
            return false;
        }

        if (run.Status != "Queued" && run.Status != "Running")
        {
            return false;
        }

        run.Cancellation.Cancel();
        return true;
    }
}

/// <summary>Runs the goals one at a time in the background (the GPU can only serve one anyway).</summary>
public class WorkflowRunner : BackgroundService
{
    private readonly WorkflowStore _store;
    private readonly IServiceScopeFactory _scopes;
    private readonly AgentOptions _options;
    private readonly ILogger<WorkflowRunner> _logger;

    public WorkflowRunner(
        WorkflowStore store,
        IServiceScopeFactory scopes,
        IOptions<AgentOptions> options,
        ILogger<WorkflowRunner> logger)
    {
        _store = store;
        _scopes = scopes;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Waits for the next goal in the line, forever (until the app stops).
        await foreach (var work in _store.Queue.ReadAllAsync(stoppingToken))
        {
            // Stops on: app shutdown, the user's cancel, or the time limit.
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, work.Cancellation.Token);
            limit.CancelAfter(TimeSpan.FromMinutes(_options.MaxRunMinutes));

            try
            {
                limit.Token.ThrowIfCancellationRequested(); // cancelled while it was waiting

                // A new scope = its own budget and diary, like a new HTTP request.
                await using var scope = _scopes.CreateAsyncScope();

                work.Live = scope.ServiceProvider.GetRequiredService<AgentRun>();
                work.Status = "Running";

                var agent = scope.ServiceProvider.GetRequiredService<AutonomousAgent>();
                work.Result = await agent.RunAsync(work.Goal, limit.Token);
                work.Status = "Completed";
            }
            catch (OperationCanceledException) when (limit.IsCancellationRequested)
            {
                if (work.Cancellation.IsCancellationRequested || stoppingToken.IsCancellationRequested)
                {
                    work.Status = "Cancelled";
                }
                else
                {
                    work.Status = "TimedOut";
                }
            }
            catch (Exception ex)
            {
                // One failed goal must not stop the runner.
                _logger.LogError(ex, "Autonomous run {Id} failed.", work.Id);
                work.Error = ex.Message;
                work.Status = "Failed";
            }
        }
    }
}
