using System.Text.Json;

namespace DocumentRAG.Services;

public static class JsonExtraction
{
    /// <summary>
    /// Returns the outermost {...} block of an LLM response (models sometimes wrap JSON
    /// in prose or code fences), or null when there is none.
    /// </summary>
    public static string? ExtractObject(string? response)
    {
        if (string.IsNullOrWhiteSpace(response))
            return null;

        var start = response.IndexOf('{');
        var end = response.LastIndexOf('}');

        return start < 0 || end <= start ? null : response[start..(end + 1)];
    }

    /// <summary>Deserialize the first JSON object in an LLM response; null on any failure.</summary>
    public static T? TryDeserialize<T>(string? response) where T : class
    {
        var json = ExtractObject(response);

        if (json == null)
            return null;

        try
        {
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
    };
}
