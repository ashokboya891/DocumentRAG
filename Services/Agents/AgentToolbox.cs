using System.Text.Json;
using DocumentRAG.Services.Observability;
using DocumentRAG.Services.SemanticKernel;
using Microsoft.Extensions.AI;

namespace DocumentRAG.Services.Agents;

/// <summary>One parameter of a tool, read from its JSON schema.</summary>
public class ToolParameter
{
    public string Name { get; set; } = "";
    public bool Required { get; set; }
}

/// <summary>
/// The only door between a model and real code: it checks the tool name and arguments,
/// runs the tool and writes it in the diary. Mistakes are returned as text ("Error: ..."),
/// so the model can read them and correct itself.
/// </summary>
public class AgentToolbox
{
    private readonly IAgentToolSource _source;
    private readonly AgentRun _run;

    public AgentToolbox(IAgentToolSource source, AgentRun run)
    {
        _source = source;
        _run = run;
    }

    public IReadOnlyList<AIFunction> Functions
    {
        get { return _source.Functions; }
    }

    /// <summary>
    /// Which tools this agent may see. submit_request is an ACTION, so it is only
    /// included when the caller allows actions.
    /// </summary>
    public IEnumerable<AIFunction> Available(bool includeActions)
    {
        var result = new List<AIFunction>();

        foreach (var function in Functions)
        {
            if (includeActions)
            {
                result.Add(function);              // allowed to act: keep every tool
            }
            else if (function.Name != AgentTools.SubmitRequest)
            {
                result.Add(function);              // not allowed: skip submit_request
            }
        }

        return result;
    }

    /// <summary>
    /// The "menu" of tools that goes into the prompt, one line per tool, for example:
    ///   - calculate: Does arithmetic exactly. ... arguments: {"expression": ...}
    /// </summary>
    public string Describe()
    {
        var lines = new List<string>();

        foreach (var function in Available(false))
        {
            // "expression"  ->  "\"expression\": ..."
            var argumentParts = new List<string>();

            foreach (var parameter in Parameters(function))
            {
                argumentParts.Add($"\"{parameter.Name}\": ...");
            }

            var arguments = string.Join(", ", argumentParts);

            // "{{" and "}}" print a real { and }, so the line shows {"expression": ...}
            lines.Add($"- {function.Name}: {function.Description} arguments: {{{arguments}}}");
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// The tool name without anything after it. Small models write "search_documents(query="
    /// as the name; the tool they meant is still clear: "search_documents".
    /// </summary>
    public static string CleanName(string? name)
    {
        if (name == null)
        {
            return "";
        }

        var clean = new System.Text.StringBuilder();

        foreach (var character in name.Trim())
        {
            if (char.IsAsciiLetterOrDigit(character) || character == '_')
            {
                clean.Append(character);
            }
            else
            {
                break; // stop at the first "(" or space
            }
        }

        return clean.ToString();
    }

    /// <summary>The value the model put inside the name, e.g. calculate(expression=3*250) gives "3*250".</summary>
    public static string InlineArgument(string? name)
    {
        if (name == null)
        {
            return "";
        }

        var trimmed = name.Trim();
        var rest = trimmed.Substring(CleanName(trimmed).Length).Trim();

        if (!rest.StartsWith('(') || !rest.EndsWith(')'))
        {
            return "";
        }

        // Inside the parentheses: "expression=3*250" or just "3*250".
        var inside = rest.Substring(1, rest.Length - 2);
        var equals = inside.IndexOf('=');

        if (equals > 0)
        {
            inside = inside.Substring(equals + 1);
        }

        return inside.Trim(' ', '\'', '"');
    }

    /// <summary>Checks and runs one tool. Always returns text, never throws for a model mistake.</summary>
    public async Task<string> InvokeAsync(
        string? name,
        IDictionary<string, object?> arguments,
        CancellationToken ct,
        bool allowActions = false)
    {
        name = CleanName(name);

        // 1. Find the tool by name, among the tools this agent may use.
        AIFunction? function = null;

        foreach (var candidate in Available(allowActions))
        {
            if (string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                function = candidate;
                break;
            }
        }

        // 2. Run it, or explain the mistake. Stage 9: one "tool" span per call (name, outcome, result
        //    length; never the arguments or the result, which can hold questions and document text).
        string result;

        // A name the model invented is recorded as "unknown": free text in a metric tag = unlimited series.
        using (var toolSpan = Telemetry.StartToolCall(function?.Name ?? "unknown", "local"))
        {
            if (function == null)
            {
                var names = new List<string>();

                foreach (var available in Available(allowActions))
                {
                    names.Add(available.Name);
                }

                result = $"Error: there is no tool '{name}'. Available: {string.Join(", ", names)}.";
            }
            else
            {
                result = await RunAsync(function, arguments, ct);
            }

            toolSpan.Completed(result, isEmpty: result == DocumentSearchPlugin.NothingFound);
        }

        // 3. Write it in the diary, e.g. "calculate(expression: 12*150)".
        var argumentTexts = new List<string>();

        foreach (var argument in arguments)
        {
            argumentTexts.Add($"{argument.Key}: {argument.Value}");
        }

        _run.Step("tool", $"{name}({string.Join(", ", argumentTexts)})", result);

        // 4. Errors and "nothing found" are not facts; everything else is evidence.
        if (!IsFailure(result))
        {
            _run.AddEvidence(result);
        }

        return result;
    }

    /// <summary>Shortcut for the most used tool.</summary>
    public Task<string> SearchAsync(string query, CancellationToken ct)
    {
        var arguments = new Dictionary<string, object?>();
        arguments["query"] = query;

        return InvokeAsync(AgentTools.Search, arguments, ct);
    }

    /// <summary>True for "nothing found" and for "Error: ..." results.</summary>
    public static bool IsFailure(string result)
    {
        if (result == DocumentSearchPlugin.NothingFound)
        {
            return true;
        }

        return result.StartsWith("Error:", StringComparison.Ordinal);
    }

    /// <summary>
    /// Turns the arguments the model wrote (JSON) into a dictionary for the tool.
    /// Small models are sloppy: they send "3*250" instead of {"expression":"3*250"},
    /// or call the argument "input". When the tool takes exactly one value, the one sent is used.
    /// </summary>
    public Dictionary<string, object?> ReadArguments(string? tool, JsonElement raw)
    {
        var result = new Dictionary<string, object?>();

        // Find the tool, to know which parameters it has.
        AIFunction? function = null;
        var toolName = CleanName(tool);

        foreach (var candidate in Functions)
        {
            if (string.Equals(candidate.Name, toolName, StringComparison.OrdinalIgnoreCase))
            {
                function = candidate;
                break;
            }
        }

        if (function == null)
        {
            return result;
        }

        var parameters = Parameters(function);

        // The name of the only parameter, when the tool has exactly one.
        string? onlyParameter = null;

        if (parameters.Count == 1)
        {
            onlyParameter = parameters[0].Name;
        }

        // Case 1: a bare value, e.g. "12*150".
        if (raw.ValueKind == JsonValueKind.String || raw.ValueKind == JsonValueKind.Number)
        {
            if (onlyParameter != null)
            {
                result[onlyParameter] = Value(raw);
            }

            return result;
        }

        if (raw.ValueKind != JsonValueKind.Object)
        {
            return result;
        }

        // Case 2: an object. Copy every property whose name matches a parameter.
        var sent = new List<JsonProperty>();

        foreach (var property in raw.EnumerateObject())
        {
            sent.Add(property);
        }

        foreach (var parameter in parameters)
        {
            foreach (var property in sent)
            {
                if (property.Name.Equals(parameter.Name, StringComparison.OrdinalIgnoreCase))
                {
                    result[parameter.Name] = Value(property.Value);
                }
            }
        }

        // Case 3: a wrong name, e.g. {"input": "12*150"}. With one parameter and one value, it is clear.
        if (result.Count == 0 && onlyParameter != null && sent.Count == 1)
        {
            result[onlyParameter] = Value(sent[0].Value);
        }

        // Case 4: the value was written inside the tool name, e.g. "calculate(expression=12*150)".
        if (result.Count == 0 && onlyParameter != null)
        {
            var inline = InlineArgument(tool);

            if (inline.Length > 0)
            {
                result[onlyParameter] = inline;
            }
        }

        return result;
    }

    private static object? Value(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            return element.GetString();
        }

        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return element.Clone();
    }

    private async Task<string> RunAsync(AIFunction function, IDictionary<string, object?> arguments, CancellationToken ct)
    {
        // 1. Every required argument must be there.
        var missing = new List<string>();

        foreach (var parameter in Parameters(function))
        {
            if (!parameter.Required)
            {
                continue;
            }

            var found = arguments.TryGetValue(parameter.Name, out var value);

            if (!found || string.IsNullOrWhiteSpace(value?.ToString()))
            {
                missing.Add(parameter.Name);
            }
        }

        if (missing.Count > 0)
        {
            return $"Error: {function.Name} needs: {string.Join(", ", missing)}.";
        }

        // 2. The calculator may only use numbers that really exist (100 is allowed for percentages).
        //    Otherwise an invented number would come back looking like a fact.
        if (function.Name == "calculate" && _run.Question.Length > 0)
        {
            var expression = arguments["expression"]?.ToString() ?? "";
            var invented = AgentGuard.UnsupportedNumbers(expression, _run.Question, _run.Evidence, _run.Known, "100");

            if (invented.Count > 0)
            {
                return $"Error: {string.Join(", ", invented)} is in neither the question nor the search results. Search for the real value first.";
            }
        }

        // 3. Run the real C# method.
        try
        {
            var value = await function.InvokeAsync(new AIFunctionArguments(arguments), ct);

            if (value == null)
            {
                return string.Empty;
            }

            return value.ToString() ?? string.Empty;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            return $"Error: {function.Name} failed: {ex.Message}";
        }
    }

    /// <summary>Reads a tool's parameters from the JSON schema that AIFunctionFactory made.</summary>
    private static List<ToolParameter> Parameters(AIFunction function)
    {
        var result = new List<ToolParameter>();

        if (!function.JsonSchema.TryGetProperty("properties", out var properties))
        {
            return result;
        }

        var requiredNames = new HashSet<string>();

        if (function.JsonSchema.TryGetProperty("required", out var requiredList))
        {
            foreach (var item in requiredList.EnumerateArray())
            {
                var requiredName = item.GetString();

                if (requiredName != null)
                {
                    requiredNames.Add(requiredName);
                }
            }
        }

        foreach (var property in properties.EnumerateObject())
        {
            var parameter = new ToolParameter();
            parameter.Name = property.Name;
            parameter.Required = requiredNames.Contains(property.Name);

            result.Add(parameter);
        }

        return result;
    }
}
