using System.Diagnostics;
using System.Text.RegularExpressions;
using OpenTelemetry;

namespace DocumentRAG.Services.Observability;

/// <summary>
/// The safety net. Runs on every finished span BEFORE any exporter sees it (it is added first).
/// Our own code already records only names, ids, counts and durations; this catches what libraries
/// or a future change might add by mistake:
///  - attributes whose NAME says secret (authorization, token, password, api key, cookie...): removed;
///  - attributes that hold message CONTENT (gen_ai prompts/answers, tool arguments/results): removed;
///  - any VALUE that looks like a JWT or a "Bearer ..." header: replaced;
///  - query strings in URLs: removed (they can carry keys or search text);
///  - the status description, when it looks like a token.
///
/// Events cannot be changed once added (.NET has no API for it), so sensitive data is kept out of
/// events at the SOURCE instead: exception recording is off in the HTTP instrumentations, and
/// <see cref="Telemetry.RecordError"/> records only the exception TYPE, never its message.
/// </summary>
public sealed partial class SensitiveDataProcessor : BaseProcessor<Activity>
{
    public const string Redacted = "[REDACTED]";

    // Name fragments of attributes that must never leave the process.
    private static readonly string[] SecretNameParts =
    [
        "authorization", "password", "passwd", "secret", "token", "api_key", "apikey", "api-key",
        "cookie", "x-flowpilot-key", "idempotency", "signing"
    ];

    // Attributes that carry message content in the gen_ai / MCP conventions.
    private static readonly HashSet<string> ContentAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "gen_ai.input.messages",
        "gen_ai.output.messages",
        "gen_ai.system_instructions",
        "gen_ai.prompt",
        "gen_ai.completion",
        "gen_ai.tool.call.arguments",
        "gen_ai.tool.call.result",
        "gen_ai.tool.definitions",
        "db.query.text",
        "db.statement"
    };

    // Token counts are fine: gen_ai.usage.input_tokens has "token" in its name but is not a secret.
    private static readonly HashSet<string> AllowedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Telemetry.Tags.GenAiInputTokens,
        Telemetry.Tags.GenAiOutputTokens,
        Telemetry.Tags.TokenType,
        "gen_ai.usage.cache_read_input_tokens",
        "gen_ai.usage.cache_creation_input_tokens",
        "gen_ai.request.max_tokens",
        "agent.llm_call_limit"
    };

    private static readonly string[] UrlAttributes = ["url.full", "http.url", "url.query", "http.target"];

    [GeneratedRegex(@"eyJ[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]{5,}")]
    private static partial Regex JwtPattern();

    [GeneratedRegex(@"Bearer\s+[A-Za-z0-9._~+/=-]+", RegexOptions.IgnoreCase)]
    private static partial Regex BearerPattern();

    public override void OnEnd(Activity activity)
    {
        // Collect first, change after: tags cannot be changed while they are being enumerated.
        var changes = new List<KeyValuePair<string, object?>>();

        foreach (var tag in activity.TagObjects)
        {
            var cleaned = Clean(tag.Key, tag.Value, out var remove);

            if (remove)
            {
                changes.Add(new KeyValuePair<string, object?>(tag.Key, null)); // SetTag(key, null) removes it
            }
            else if (!Equals(cleaned, tag.Value))
            {
                changes.Add(new KeyValuePair<string, object?>(tag.Key, cleaned));
            }
        }

        foreach (var change in changes)
        {
            activity.SetTag(change.Key, change.Value);
        }

        if (activity.StatusDescription != null)
        {
            if (!OwnSources.Contains(activity.Source.Name))
            {
                // Libraries put the exception MESSAGE here (seen: "Retry failed after 4 tries. (No connection
                // ... localhost:11434)"). Messages can contain request data; error.type says what failed.
                activity.SetStatus(activity.Status, LibraryErrorDescription);
            }
            else if (LooksSecret(activity.StatusDescription))
            {
                activity.SetStatus(activity.Status, Redacted);
            }
        }
    }

    public const string LibraryErrorDescription = "Error details removed; see error.type.";

    /// <summary>Our sources only write fixed texts or exception TYPES as status descriptions.</summary>
    private static readonly HashSet<string> OwnSources = new HashSet<string>(StringComparer.Ordinal) { Telemetry.SourceName };

    /// <summary>The cleaned value; remove = drop the attribute entirely.</summary>
    internal static object? Clean(string key, object? value, out bool remove)
    {
        remove = false;

        if (ContentAttributes.Contains(key))
        {
            remove = true;
            return null;
        }

        if (!AllowedNames.Contains(key) && IsSecretName(key))
        {
            remove = true;
            return null;
        }

        if (value is not string text)
        {
            return value;
        }

        if (Array.IndexOf(UrlAttributes, key) >= 0)
        {
            if (key is "url.query")
            {
                remove = true;
                return null;
            }

            var question = text.IndexOf('?');
            text = question >= 0 ? text.Substring(0, question) : text;
        }

        text = JwtPattern().Replace(text, Redacted);
        text = BearerPattern().Replace(text, "Bearer " + Redacted);
        return text;
    }

    internal static bool IsSecretName(string key)
    {
        var lower = key.ToLowerInvariant();

        foreach (var part in SecretNameParts)
        {
            if (lower.Contains(part))
            {
                return true;
            }
        }

        return false;
    }

    private static bool LooksSecret(string text)
    {
        return JwtPattern().IsMatch(text) || BearerPattern().IsMatch(text);
    }
}
