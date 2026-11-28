using System.Diagnostics;
using Microsoft.SemanticKernel;

namespace DocumentRAG.Services.SemanticKernel;

/// <summary>
/// Section 6.4/6.5 — an auto-function-invocation FILTER: middleware that wraps every
/// function the model calls automatically. Used here to trace calls and to stop
/// runaway tool loops; the same hook can add authorization, caching or argument checks.
/// </summary>
public sealed class ToolCallTraceFilter : IAutoFunctionInvocationFilter
{
    private readonly AgentTrace _trace;
    private readonly int _maxRounds;
    private readonly ILogger<ToolCallTraceFilter> _logger;

    public ToolCallTraceFilter(
        AgentTrace trace,
        Microsoft.Extensions.Options.IOptions<Models.Options.SemanticKernelOptions> options,
        ILogger<ToolCallTraceFilter> logger)
    {
        _trace = trace;
        _maxRounds = Math.Max(1, options.Value.MaxToolRounds);
        _logger = logger;
    }

    public async Task OnAutoFunctionInvocationAsync(
        AutoFunctionInvocationContext context,
        Func<AutoFunctionInvocationContext, Task> next)
    {
        var timer = Stopwatch.StartNew();

        await next(context);

        var result = context.Result.GetValue<object>()?.ToString() ?? string.Empty;

        _trace.RecordCall(new ToolCallRecord(
            context.RequestSequenceIndex + 1,
            context.Function.PluginName ?? string.Empty,
            context.Function.Name,
            ToDictionary(context.Arguments),
            Preview(result),
            Math.Round(timer.Elapsed.TotalMilliseconds, 1),
            "Model (auto)"));

        _logger.LogInformation(
            "SK auto-invoked {Plugin}.{Function}({Args}) in {Ms:F0} ms (round {Round}).",
            context.Function.PluginName,
            context.Function.Name,
            string.Join(", ", ToDictionary(context.Arguments).Select(a => $"{a.Key}={a.Value}")),
            timer.Elapsed.TotalMilliseconds,
            context.RequestSequenceIndex + 1);

        // Stop the model from searching forever: after the limit, end the loop and
        // let it answer from what it has.
        if (context.RequestSequenceIndex + 1 >= _maxRounds)
            context.Terminate = true;
    }

    internal static Dictionary<string, string?> ToDictionary(KernelArguments? arguments) =>
        arguments?.ToDictionary(a => a.Key, a => a.Value?.ToString()) ?? [];

    internal static string Preview(string text) =>
        text.Length <= 300 ? text : text[..300] + "...";
}
