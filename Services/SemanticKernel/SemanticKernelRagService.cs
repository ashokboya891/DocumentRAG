using System.Diagnostics;
using System.Text.Json.Serialization;
using DocumentRAG.Models.Options;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using Microsoft.SemanticKernel.Services;

namespace DocumentRAG.Services.SemanticKernel;

public record SkAnswer(
    string Question,
    string Answer,
    string Approach,
    string Model,
    IReadOnlyList<ToolCallRecord> ToolCalls,
    IReadOnlyList<SkSource> Sources,
    int ModelRounds,
    double ElapsedMs);

public record SkSource(int Citation, string FileName, int ChunkIndex, int ParentChunkIndex);

/// <summary>Section 6.3 structured output: the shape the model must return.</summary>
public class QuestionClassification
{
    [JsonPropertyName("category")]
    public string Category { get; set; } = "Unclear";

    [JsonPropertyName("needsDocuments")]
    public bool NeedsDocuments { get; set; }

    [JsonPropertyName("confidence")]
    public double Confidence { get; set; }

    [JsonPropertyName("reason")]
    public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// Three ways to answer with Semantic Kernel, from most to least code-controlled:
///
///  1. AnswerWithPipelineAsync — our code calls the native function, then the prompt
///     function (6.2 + 6.3). Deterministic: always exactly one search.
///  2. AskAsync(autoInvoke: true) — the MODEL decides whether / how often to call
///     search_documents and SK runs the calls automatically (6.4, auto invocation).
///  3. AskAsync(autoInvoke: false) — the model requests calls, OUR loop inspects and
///     runs them (6.4, manual invocation: the hook for approval, limits, logging).
/// </summary>
public class SemanticKernelRagService
{
    public const string PromptPluginName = "DocumentPrompts";

    private const string AgentInstructions = $"""
        You are the company's policy assistant. You answer employees' questions.

        - For any question about company rules, policies, procedures or benefits, call the
          search_documents tool with a focused query before answering. If the results do not
          answer the question, you may search once more with different wording.
        - Answer ONLY from the tool results and cite the source numbers exactly as given, e.g. [2].
        - If the tool results do not contain the answer, reply exactly:
          "{PromptTemplates.NotFoundAnswer}"
        - For general-knowledge questions unrelated to the company, answer briefly from
          general knowledge and say that the answer is not from the company documents.
        - Keep answers concise: at most 5 sentences.
        """;

    private readonly Kernel _kernel;
    private readonly AgentTrace _trace;
    private readonly SemanticKernelOptions _options;
    private readonly ILogger<SemanticKernelRagService> _logger;

    public SemanticKernelRagService(
        Kernel kernel,
        AgentTrace trace,
        IOptions<SemanticKernelOptions> options,
        ILogger<SemanticKernelRagService> logger)
    {
        _kernel = kernel;
        _trace = trace;
        _options = options.Value;
        _logger = logger;
    }

    public Kernel Kernel => _kernel;

    /// <summary>6.2 + 6.3: explicit pipeline — native function, then prompt function.</summary>
    public async Task<SkAnswer> AnswerWithPipelineAsync(string question, CancellationToken cancellationToken = default)
    {
        var timer = Stopwatch.StartNew();

        // Manual invocation of a NATIVE function through the kernel (filters and
        // telemetry still apply, unlike calling the C# method directly).
        var searchTimer = Stopwatch.StartNew();

        var context = await _kernel.InvokeAsync<string>(
            DocumentSearchPlugin.PluginName,
            "search_documents",
            new KernelArguments { ["query"] = question },
            cancellationToken) ?? string.Empty;

        _trace.RecordCall(new ToolCallRecord(
            1, DocumentSearchPlugin.PluginName, "search_documents",
            new Dictionary<string, string?> { ["query"] = question },
            ToolCallTraceFilter.Preview(context),
            Math.Round(searchTimer.Elapsed.TotalMilliseconds, 1),
            "Code (explicit)"));

        string answer;

        if (context == DocumentSearchPlugin.NothingFound)
        {
            answer = PromptTemplates.NotFoundAnswer;
        }
        else
        {
            // PROMPT function loaded from Prompts/DocumentPrompts/AnswerWithCitations:
            // {{$question}} and {{$context}} are filled from KernelArguments.
            var result = await _kernel.InvokeAsync(
                PromptPluginName,
                "AnswerWithCitations",
                new KernelArguments { ["question"] = question, ["context"] = context },
                cancellationToken);

            answer = result.ToString().Trim();
        }

        return Build(question, answer, "Pipeline (native function -> prompt function)", 1, timer);
    }

    /// <summary>6.3: prompt function with structured (JSON) output.</summary>
    public async Task<(QuestionClassification? Classification, string Raw)> ClassifyAsync(
        string question,
        CancellationToken cancellationToken = default)
    {
        // Overrides the prompt's default settings for this call: ask the server for a
        // JSON object. Prompt + response_format together make the output parseable.
        var settings = new OpenAIPromptExecutionSettings
        {
            ResponseFormat = "json_object",
            Temperature = 0,
            MaxTokens = 150
        };

        var result = await _kernel.InvokeAsync(
            PromptPluginName,
            "ClassifyQuestion",
            new KernelArguments(settings) { ["question"] = question },
            cancellationToken);

        var raw = result.ToString();

        return (JsonExtraction.TryDeserialize<QuestionClassification>(raw), raw);
    }

    /// <summary>6.4: LLM function calling over the Documents plugin.</summary>
    public async Task<SkAnswer> AskAsync(string question, bool autoInvoke, CancellationToken cancellationToken = default)
    {
        var timer = Stopwatch.StartNew();
        var chat = _kernel.GetRequiredService<IChatCompletionService>();

        var history = new ChatHistory(AgentInstructions);
        history.AddUserMessage(question);

        // Only the native search functions are offered as tools — not the prompt
        // functions, which are building blocks for our own code.
        var tools = _kernel.Plugins[DocumentSearchPlugin.PluginName].ToList();

        var settings = new OpenAIPromptExecutionSettings
        {
            FunctionChoiceBehavior = FunctionChoiceBehavior.Auto(tools, autoInvoke: autoInvoke),
            Temperature = 0.1,
            MaxTokens = 600
        };

        if (autoInvoke)
        {
            // SK sends the tool schemas, runs every call the model requests (through
            // ToolCallTraceFilter), feeds results back, and repeats until the model answers.
            var reply = await chat.GetChatMessageContentAsync(history, settings, _kernel, cancellationToken);

            var rounds = _trace.ToolCalls.Select(c => c.Round).DefaultIfEmpty(0).Max() + 1;

            return Build(question, Text(reply), "Function calling (auto invocation)", rounds, timer);
        }

        // Manual invocation: the model only REQUESTS calls; this loop decides whether
        // to run them. This is where approval, argument validation or limits go.
        for (var round = 1; round <= _options.MaxToolRounds; round++)
        {
            var reply = await chat.GetChatMessageContentAsync(history, settings, _kernel, cancellationToken);
            var calls = FunctionCallContent.GetFunctionCalls(reply).ToList();

            if (calls.Count == 0)
                return Build(question, Text(reply), "Function calling (manual invocation)", round, timer);

            history.Add(reply); // the assistant message carrying the tool calls

            foreach (var call in calls)
            {
                var callTimer = Stopwatch.StartNew();
                var arguments = ToolCallTraceFilter.ToDictionary(call.Arguments);

                FunctionResultContent resultContent;

                try
                {
                    resultContent = await call.InvokeAsync(_kernel, cancellationToken);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    // Tell the model the call failed instead of crashing the request.
                    _logger.LogWarning(ex, "Tool {Function} failed.", call.FunctionName);
                    resultContent = new FunctionResultContent(call, $"Error: {ex.Message}");
                }

                _trace.RecordCall(new ToolCallRecord(
                    round, call.PluginName ?? string.Empty, call.FunctionName, arguments,
                    ToolCallTraceFilter.Preview(resultContent.Result?.ToString() ?? string.Empty),
                    Math.Round(callTimer.Elapsed.TotalMilliseconds, 1),
                    "Code (manual)"));

                history.Add(resultContent.ToChatMessage());
            }
        }

        // Out of rounds: ask for a final answer without tools.
        history.AddUserMessage("Answer now using only the tool results above.");

        var final = await chat.GetChatMessageContentAsync(
            history,
            new OpenAIPromptExecutionSettings { Temperature = 0.1, MaxTokens = 600 },
            _kernel,
            cancellationToken);

        return Build(question, Text(final), "Function calling (manual invocation)", _options.MaxToolRounds + 1, timer);
    }

    private SkAnswer Build(string question, string answer, string approach, int rounds, Stopwatch timer)
    {
        var sources = _trace.Sources
            .Select((s, i) => new SkSource(i + 1, s.FileName, s.ChunkIndex, s.ParentChunkIndex))
            .ToList();

        return new SkAnswer(
            question,
            string.IsNullOrWhiteSpace(answer) ? PromptTemplates.NotFoundAnswer : answer,
            approach,
            ModelName(),
            _trace.ToolCalls,
            sources,
            rounds,
            Math.Round(timer.Elapsed.TotalMilliseconds, 1));
    }

    private string ModelName() =>
        _kernel.GetRequiredService<IChatCompletionService>().GetModelId() ?? "unknown";

    private static string Text(ChatMessageContent reply) => reply.Content?.Trim() ?? string.Empty;
}
