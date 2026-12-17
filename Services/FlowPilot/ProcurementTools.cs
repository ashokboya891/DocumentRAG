#pragma warning disable SKEXP0040 // OperationSelectionPredicate is marked "experimental" in Semantic Kernel 1.82.

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using DocumentRAG.Models.Options;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Plugins.OpenApi;

namespace DocumentRAG.Services.FlowPilot;

/// <summary>One operation found in the Procurement app's Swagger, and whether the agent may use it.</summary>
public class DiscoveredOperation
{
    public string OperationId { get; set; } = "";
    public string Method { get; set; } = "";
    public string Path { get; set; } = "";
    public string Summary { get; set; } = "";
    public bool Allowed { get; set; }
    public bool Write { get; set; }
}

/// <summary>
/// Downloads the Procurement app's Swagger (OpenAPI) file once and keeps it.
/// If the app was not running at first, the next request tries again.
/// </summary>
public class ProcurementSpec
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly FlowPilotOptions _options;
    private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
    private string? _json;

    public ProcurementSpec(IHttpClientFactory httpFactory, IOptions<FlowPilotOptions> options)
    {
        _httpFactory = httpFactory;
        _options = options.Value;
    }

    public async Task<string> GetJsonAsync(CancellationToken ct)
    {
        if (_json != null)
        {
            return _json;
        }

        await _lock.WaitAsync(ct);

        try
        {
            if (_json == null)
            {
                var http = _httpFactory.CreateClient(FlowPilotRegistration.ProcurementHttpClient);
                var url = new Uri(new Uri(_options.ProcurementBaseUrl), "swagger/v1/swagger.json");

                try
                {
                    _json = await http.GetStringAsync(url, ct);
                }
                catch (HttpRequestException ex)
                {
                    throw new InvalidOperationException($"The Procurement app is not reachable at {url}. Start it (ProcurementDemo) and try again. ({ex.Message})");
                }
            }

            return _json;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Every operation in the Swagger file, marked allowed or not. (Shown on the developer page.)</summary>
    public async Task<List<DiscoveredOperation>> DiscoverAsync(CancellationToken ct)
    {
        var result = new List<DiscoveredOperation>();

        using var document = JsonDocument.Parse(await GetJsonAsync(ct));

        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                var id = "";
                var summary = "";

                if (operation.Value.TryGetProperty("operationId", out var idElement))
                {
                    id = idElement.GetString() ?? "";
                }

                if (operation.Value.TryGetProperty("summary", out var summaryElement))
                {
                    summary = summaryElement.GetString() ?? "";
                }

                result.Add(new DiscoveredOperation
                {
                    OperationId = id,
                    Method = operation.Name.ToUpperInvariant(),
                    Path = path.Name,
                    Summary = summary,
                    Allowed = _options.AllowedOperations.Contains(id),
                    Write = _options.WriteOperations.Contains(id)
                });
            }
        }

        return result;
    }
}

/// <summary>
/// Step 3 + 4: turns the allowed Swagger operations into agent tools, with Semantic Kernel's OpenAPI importer
/// (we write no wrapper per endpoint). Made per request, because every HTTP call these tools make carries
/// THIS user's token: the Procurement app then decides what the user may see and do, not FlowPilot.
/// </summary>
public class ProcurementTools
{
    private readonly ProcurementSpec _spec;
    private readonly IHttpClientFactory _httpFactory;
    private readonly FlowPilotOptions _options;

    public ProcurementTools(ProcurementSpec spec, IHttpClientFactory httpFactory, IOptions<FlowPilotOptions> options)
    {
        _spec = spec;
        _httpFactory = httpFactory;
        _options = options.Value;
    }

    public bool IsWrite(string operationId)
    {
        return _options.WriteOperations.Contains(operationId);
    }

    /// <summary>The allowed operations as functions the model can call. Key = the operationId.</summary>
    public async Task<Dictionary<string, AIFunction>> CreateForUserAsync(string userToken, CancellationToken ct)
    {
        var json = await _spec.GetJsonAsync(ct);
        var baseUrl = new Uri(_options.ProcurementBaseUrl);

        var parameters = new OpenApiFunctionExecutionParameters
        {
            HttpClient = _httpFactory.CreateClient(FlowPilotRegistration.ProcurementHttpClient),
            ServerUrlOverride = baseUrl,

            // Semantic Kernel refuses to call URLs that are not on this list (and private addresses like localhost
            // unless allowed): a Swagger file can't send the agent somewhere else.
            ServerUrlValidationOptions = new RestApiOperationServerUrlValidationOptions
            {
                AllowedBaseUrls = new List<Uri> { baseUrl },
                AllowPrivateNetworkAccess = true
            },

            // The allow-list: only these operations become tools.
            OperationSelectionPredicate = context => _options.AllowedOperations.Contains(context.Id ?? ""),

            // The request body's fields (decision, reason) become plain parameters for the model.
            EnableDynamicPayload = true,
            EnablePayloadNamespacing = false,

            // Step 4: every call goes out as THIS user.
            AuthCallback = (request, cancellationToken) =>
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", userToken);
                return Task.CompletedTask;
            }
        };

        var kernel = new Kernel();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var plugin = await kernel.CreatePluginFromOpenApiAsync("procurement", stream, parameters, ct);

        var result = new Dictionary<string, AIFunction>();

        foreach (var function in plugin)
        {
            // WithKernel: the function can now run on its own, called through the AIFunction door like our C# tools.
            result[function.Name] = function.WithKernel(kernel);
        }

        return result;
    }

    /// <summary>The text body the API answered, without Semantic Kernel's wrapper.</summary>
    public static string ReadResult(object? value)
    {
        if (value == null)
        {
            return "";
        }

        if (value is RestApiOperationResponse response)
        {
            return response.Content?.ToString() ?? "";
        }

        if (value is JsonElement element && element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty("content", out var content))
        {
            if (content.ValueKind == JsonValueKind.String)
            {
                return content.GetString() ?? "";
            }

            return content.GetRawText();
        }

        return value.ToString() ?? "";
    }
}
