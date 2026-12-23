using OpenTelemetry;
using OpenTelemetry.Logs;

namespace DocumentRAG.Services.Observability;

/// <summary>
/// Logs exported through OpenTelemetry keep their TEMPLATE and their NUMBERS, never their text values.
///
///   _logger.LogInformation("Retrieval: query '{Query}', top vector {Top:F3}", query, top);
///   exported: body "Retrieval: query '{Query}', top vector {Top:F3}", Top = 0.812   (Query dropped)
///
/// Text values are where questions, file names, document text and error bodies end up; numbers are
/// timings, counts and scores. (The normal console log is unchanged; this only affects export.)
/// </summary>
public sealed class SensitiveLogProcessor : BaseProcessor<LogRecord>
{
    public override void OnEnd(LogRecord data)
    {
        data.FormattedMessage = null;

        if (data.Attributes == null)
        {
            return;
        }

        var kept = new List<KeyValuePair<string, object?>>();

        foreach (var attribute in data.Attributes)
        {
            if (attribute.Key == "{OriginalFormat}" || IsNumber(attribute.Value))
            {
                kept.Add(attribute);
            }
        }

        data.Attributes = kept;
    }

    private static bool IsNumber(object? value)
    {
        return value is int or long or short or byte or double or float or decimal or bool or TimeSpan;
    }
}
