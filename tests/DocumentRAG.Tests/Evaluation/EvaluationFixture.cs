using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DocumentRAG.Tests.Evaluation;

/// <summary>
/// Hosts the real DocumentRAG app in-process against the local Qdrant / Ollama /
/// Cross-Encoder services, uploads the bundled evaluation documents (duplicates are
/// skipped by the API), and loads the regression thresholds.
/// When a required service is down, every evaluation test is skipped with the reason.
/// </summary>
public sealed class EvaluationFixture : IAsyncLifetime
{
    private WebApplicationFactory<Program>? _factory;

    public HttpClient Client { get; private set; } = default!;

    public JsonElement Thresholds { get; private set; }

    /// <summary>Non-null when the evaluation tests cannot run.</summary>
    public string? SkipReason { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Thresholds = JsonDocument.Parse(
            await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "evaluation-thresholds.json"))).RootElement;

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            // Measure the pipeline, not the cache; no background warm-up competing for the GPU.
            builder.UseSetting("Rag:ResponseCacheMinutes", "0");
            builder.UseSetting("Llm:Ollama:WarmUpOnStartup", "false");
        });

        Client = _factory.CreateClient();
        Client.Timeout = TimeSpan.FromMinutes(60);

        try
        {
            using var health = JsonDocument.Parse(await Client.GetStringAsync("/health"));
            var checks = health.RootElement.GetProperty("checks");

            var down = new[] { "qdrant", "ollama" }
                .Where(name => checks.GetProperty(name).GetProperty("status").GetString() != "Healthy")
                .ToList();

            if (down.Count > 0)
            {
                SkipReason = $"Required services are not healthy: {string.Join(", ", down)}. Start them to run evaluation tests.";
                return;
            }
        }
        catch (Exception ex)
        {
            SkipReason = $"Health check failed: {ex.Message}";
            return;
        }

        await UploadBundledDocumentsAsync();
    }

    private async Task UploadBundledDocumentsAsync()
    {
        var folder = Path.Combine(TestPaths.ProjectRoot, "Evaluation", "documents");

        foreach (var pdf in Directory.GetFiles(folder, "*.pdf"))
        {
            using var content = new MultipartFormDataContent();
            using var file = new StreamContent(File.OpenRead(pdf));
            content.Add(file, "file", Path.GetFileName(pdf));

            var response = await Client.PostAsync("/documents/upload", content);
            response.EnsureSuccessStatusCode();
        }
    }

    public async Task<JsonElement> PostAsync(string url, object body)
    {
        var response = await Client.PostAsJsonAsync(url, body, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, $"{url} returned {(int)response.StatusCode}: {text}");

        return JsonDocument.Parse(text).RootElement.Clone();
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();

        if (_factory != null)
            await _factory.DisposeAsync();
    }
}
