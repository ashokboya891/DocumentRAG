using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace DocumentRAG.Services.FlowPilot;

/// <summary>A purchase request as the Procurement API returns it.</summary>
public class ProcurementRequest
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Justification { get; set; } = "";
    public string Department { get; set; } = "";
    public string Category { get; set; } = "";
    public string Vendor { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Total { get; set; }
    public bool HasQuotation { get; set; }
    public string RequesterId { get; set; } = "";
    public string RequesterName { get; set; } = "";
    public string Stage { get; set; } = "";
    public int Version { get; set; }
    public int ContentVersion { get; set; }
}

public class ProcurementSummary
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Stage { get; set; } = "";
}

public class ProcurementDecision
{
    public string Stage { get; set; } = "";
    public int ContentVersion { get; set; }
    public string Decision { get; set; } = "";
    public string Reason { get; set; } = "";
    public string DecidedById { get; set; } = "";
    public string DecidedByName { get; set; } = "";
    public DateTimeOffset DecidedAt { get; set; }
}

/// <summary>The status code and body the Procurement app answered.</summary>
public class ProcurementReply
{
    public int StatusCode { get; set; }
    public string Body { get; set; } = "";
}

/// <summary>
/// FlowPilot's OWN typed calls to the Procurement API (plain C#, no AI): used to execute a confirmed
/// proposal and by shadow mode. Every call carries a token: the user's, or the read-only service token.
/// The agent's tools are separate: they come from the Swagger file (<see cref="ProcurementTools"/>).
/// </summary>
public class ProcurementClient
{
    private readonly HttpClient _http;

    public ProcurementClient(HttpClient http)
    {
        _http = http;
    }

    /// <summary>Null when it does not exist or this token may not see it.</summary>
    public async Task<ProcurementRequest?> GetRequestAsync(int id, string token, CancellationToken ct)
    {
        using var message = Build(HttpMethod.Get, $"api/purchase-requests/{id}", token);
        using var response = await _http.SendAsync(message, ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ProcurementRequest>(ct);
    }

    public async Task<List<ProcurementDecision>> GetHistoryAsync(int id, string token, CancellationToken ct)
    {
        using var message = Build(HttpMethod.Get, $"api/purchase-requests/{id}/history", token);
        using var response = await _http.SendAsync(message, ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new List<ProcurementDecision>();
        }

        response.EnsureSuccessStatusCode();
        var history = await response.Content.ReadFromJsonAsync<List<ProcurementDecision>>(ct);

        return history ?? new List<ProcurementDecision>();
    }

    public async Task<List<ProcurementSummary>> ListAsync(string token, CancellationToken ct)
    {
        using var message = Build(HttpMethod.Get, "api/purchase-requests", token);
        using var response = await _http.SendAsync(message, ct);

        response.EnsureSuccessStatusCode();
        var list = await response.Content.ReadFromJsonAsync<List<ProcurementSummary>>(ct);

        return list ?? new List<ProcurementSummary>();
    }

    /// <summary>
    /// Executes a decision. If-Match = the version the user saw; Idempotency-Key = sent again on a retry,
    /// the app applies it only once.
    /// </summary>
    public async Task<ProcurementReply> DecideAsync(
        int id, string decision, string reason, int version, string idempotencyKey, string token, CancellationToken ct)
    {
        using var message = Build(HttpMethod.Post, $"api/purchase-requests/{id}/decisions", token);
        message.Headers.TryAddWithoutValidation("If-Match", version.ToString());
        message.Headers.Add("Idempotency-Key", idempotencyKey);
        message.Content = JsonContent.Create(new { decision, reason });

        using var response = await _http.SendAsync(message, ct);

        return new ProcurementReply
        {
            StatusCode = (int)response.StatusCode,
            Body = await response.Content.ReadAsStringAsync(ct)
        };
    }

    private static HttpRequestMessage Build(HttpMethod method, string path, string token)
    {
        var message = new HttpRequestMessage(method, path);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return message;
    }
}
