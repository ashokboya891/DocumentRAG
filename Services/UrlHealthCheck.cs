using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace DocumentRAG.Services;

/// <summary>Pings a dependency URL (Qdrant, Ollama, Cross-Encoder) for /health.</summary>
public class UrlHealthCheck : IHealthCheck
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _url;

    public UrlHealthCheck(IHttpClientFactory httpClientFactory, string url)
    {
        _httpClientFactory = httpClientFactory;
        _url = url;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("health");

            using var response = await client.GetAsync(_url, cancellationToken);

            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy(_url)
                : new HealthCheckResult(context.Registration.FailureStatus, $"{_url} returned {(int)response.StatusCode}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, $"{_url} unreachable: {ex.Message}");
        }
    }
}
