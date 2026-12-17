using System.Net.Http.Json;

namespace ProcurementDemo.Services;

/// <summary>What happened, sent to FlowPilot. Only ids and versions: FlowPilot reads the details through the API.</summary>
public class WorkflowEvent
{
    /// <summary>"RequestAtStage" (a request arrived at a desk) or "DecisionMade" (a person decided).</summary>
    public string Type { get; set; } = "";
    public int RequestId { get; set; }
    public string Stage { get; set; } = "";
    public int ContentVersion { get; set; }
}

/// <summary>
/// Tells FlowPilot (webhook) that something happened, so shadow mode can look at it.
/// If FlowPilot is down the event is lost, and the app still works: FlowPilot is optional for this app.
/// (A real system would use an "outbox" table so no event is ever lost.)
/// </summary>
public class FlowPilotNotifier
{
    private readonly HttpClient _http;
    private readonly IConfiguration _configuration;
    private readonly ILogger<FlowPilotNotifier> _logger;

    public FlowPilotNotifier(HttpClient http, IConfiguration configuration, ILogger<FlowPilotNotifier> logger)
    {
        _http = http;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task SendAsync(WorkflowEvent workflowEvent)
    {
        var url = _configuration["FlowPilot:EventsUrl"];
        var key = _configuration["FlowPilot:EventsKey"];

        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, url);
            message.Headers.Add("X-FlowPilot-Key", key);
            message.Content = JsonContent.Create(workflowEvent);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var response = await _http.SendAsync(message, timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("FlowPilot refused event {Type} for request {Id}: {Status}",
                    workflowEvent.Type, workflowEvent.RequestId, (int)response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("FlowPilot is not reachable; event {Type} for request {Id} was not delivered: {Message}",
                workflowEvent.Type, workflowEvent.RequestId, ex.Message);
        }
    }
}
