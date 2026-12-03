using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// The LLM with native tool calling (Ollama's OpenAI-compatible API), used by topics 7.4 and 7.9.
/// It wraps the real chat client and counts every call, including the ones
/// Agent Framework makes inside its own loop.
/// </summary>
public class AgentChatClient : DelegatingChatClient
{
    private readonly AgentRun _run;

    public AgentChatClient(IChatClient inner, AgentRun run)
        : base(inner)
    {
        _run = run;
    }

    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        _run.SpendLlmCall();
        return base.GetResponseAsync(messages, WithLimits(options), cancellationToken);
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        _run.SpendLlmCall();

        await foreach (var update in base.GetStreamingResponseAsync(messages, WithLimits(options), cancellationToken))
        {
            yield return update;
        }
    }

    // The real client is shared by all requests: a finished request must not dispose it.
    protected override void Dispose(bool disposing)
    {
    }

    /// <summary>Default temperature and answer length, unless the caller set them.</summary>
    private static ChatOptions WithLimits(ChatOptions? options)
    {
        ChatOptions copy;

        if (options == null)
        {
            copy = new ChatOptions();
        }
        else
        {
            copy = options.Clone();
        }

        if (copy.Temperature == null)
        {
            copy.Temperature = 0.1f;
        }

        if (copy.MaxOutputTokens == null)
        {
            copy.MaxOutputTokens = 500;
        }

        return copy;
    }
}

/// <summary>
/// A tool handed to Agent Framework. When the framework calls it, the call goes
/// through our toolbox, so it is checked and written in the diary like every other call.
/// </summary>
public class GuardedFunction : DelegatingAIFunction
{
    private readonly AgentToolbox _tools;
    private readonly bool _allowActions;

    public GuardedFunction(AIFunction inner, AgentToolbox tools, bool allowActions)
        : base(inner)
    {
        _tools = tools;
        _allowActions = allowActions;
    }

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        return await _tools.InvokeAsync(Name, arguments, cancellationToken, _allowActions);
    }
}
