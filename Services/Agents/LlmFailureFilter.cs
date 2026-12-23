using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// Security and evaluation suite: when the LLM provider is down, slow or failing, the agent endpoints answer
/// 503 "the AI model is not available" instead of an unhandled 500 (which, in Development, showed a full
/// stack trace with the provider's URL and error body).
///
/// Only PROVIDER failures are translated; a bug in our own code still surfaces as a 500.
/// The client cancelling its own request is not a provider failure either.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class LlmFailureFilterAttribute : Attribute, IExceptionFilter
{
    public const string Title = "The AI model is not available right now.";

    public void OnException(ExceptionContext context)
    {
        if (!IsProviderFailure(context.Exception, context.HttpContext.RequestAborted))
        {
            return;
        }

        context.Result = new ObjectResult(new ProblemDetails
        {
            Status = StatusCodes.Status503ServiceUnavailable,
            Title = Title,
            Detail = "Nothing was changed. Try again in a minute.",
            Extensions = { ["traceId"] = Activity.Current?.TraceId.ToHexString() }
        })
        {
            StatusCode = StatusCodes.Status503ServiceUnavailable
        };

        context.ExceptionHandled = true;
    }

    /// <summary>
    /// Network errors, timeouts and error answers from the model's API, also when wrapped
    /// (the OpenAI client wraps its retries in an AggregateException).
    /// </summary>
    public static bool IsProviderFailure(Exception exception, CancellationToken requestAborted)
    {
        switch (exception)
        {
            case AggregateException aggregate:
                return aggregate.InnerExceptions.Count > 0
                       && aggregate.InnerExceptions.All(inner => IsProviderFailure(inner, requestAborted));

            case HttpRequestException:
            case TimeoutException:
            case System.ClientModel.ClientResultException:
                return true;

            // HttpClient's timeout is a TaskCanceledException; the user's own cancel is not a provider failure.
            case TaskCanceledException:
                return !requestAborted.IsCancellationRequested;

            default:
                return exception.InnerException != null
                       && exception is not OperationCanceledException
                       && IsProviderFailure(exception.InnerException, requestAborted)
                       && exception.GetType().Namespace?.StartsWith("Anthropic", StringComparison.Ordinal) == true;
        }
    }
}
