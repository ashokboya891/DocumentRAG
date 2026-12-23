using System.Collections.Concurrent;
using DocumentRAG.Models.Options;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Client;

namespace DocumentRAG.Services.Mcp;

/// <summary>One tool found on an external MCP server, and whether our agent may use it.</summary>
public record McpToolInfo(string Server, string Name, string? Description, bool ReadOnly, bool Allowed, string Reason);

/// <summary>One configured external server: connected or not, and its tools.</summary>
public record McpServerStatus(string Name, string Transport, bool Enabled, bool Connected, string? Error, IReadOnlyList<McpToolInfo> Tools);

/// <summary>A tool our agent may call, with the server it lives on.</summary>
public record McpAllowedTool(string Server, McpClientTool Tool);

/// <summary>
/// MCP CLIENT side: this app connects to OTHER MCP servers and uses their tools.
///
///   initialize  ->  tools/list  ->  (the model picks a tool)  ->  tools/call
///
/// Connections are expensive (stdio starts a process, e.g. "npx ..."), so each server is
/// connected once, on first use, and kept open for the app's lifetime (singleton).
/// A server that fails is retried on the next request instead of breaking the app.
/// </summary>
public sealed class McpClientHub : IAsyncDisposable
{
    private readonly McpOptions _options;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<McpClientHub> _logger;
    private readonly IHostEnvironment _environment;

    private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
    private readonly Dictionary<string, McpClient> _clients = new Dictionary<string, McpClient>(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _errors = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public McpClientHub(IOptions<McpOptions> options, ILoggerFactory loggerFactory, IHostEnvironment environment)
    {
        _options = options.Value;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<McpClientHub>();
        _environment = environment;
    }

    /// <summary>Every configured server with its tools, allowed or not (for the status endpoint).</summary>
    public async Task<IReadOnlyList<McpServerStatus>> StatusAsync(CancellationToken ct)
    {
        var result = new List<McpServerStatus>();

        foreach (var (name, settings) in _options.Clients)
        {
            if (!settings.Enabled)
            {
                result.Add(new McpServerStatus(name, settings.Transport, false, false, null, []));
                continue;
            }

            var client = await ConnectAsync(name, settings, ct);

            if (client == null)
            {
                result.Add(new McpServerStatus(name, settings.Transport, true, false, ErrorOf(name), []));
                continue;
            }

            try
            {
                var tools = await client.ListToolsAsync(cancellationToken: ct);
                var infos = tools.Select(t => Describe(name, settings, t)).ToList();
                result.Add(new McpServerStatus(name, settings.Transport, true, true, null, infos));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                await ForgetAsync(name, ex);
                result.Add(new McpServerStatus(name, settings.Transport, true, false, ex.Message, []));
            }
        }

        return result;
    }

    /// <summary>The tools our agent may call, from every server that is reachable right now.</summary>
    public async Task<IReadOnlyList<McpAllowedTool>> AllowedToolsAsync(CancellationToken ct)
    {
        var result = new List<McpAllowedTool>();

        foreach (var (name, settings) in _options.Clients)
        {
            if (!settings.Enabled)
            {
                continue;
            }

            var client = await ConnectAsync(name, settings, ct);

            if (client == null)
            {
                continue; // an unreachable server only removes its own tools
            }

            try
            {
                foreach (var tool in await client.ListToolsAsync(cancellationToken: ct))
                {
                    if (Describe(name, settings, tool).Allowed)
                    {
                        result.Add(new McpAllowedTool(name, tool));
                    }
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                await ForgetAsync(name, ex);
            }
        }

        return result;
    }

    /// <summary>
    /// The allow-list rule. A tool from someone else's server is untrusted code with side effects:
    ///  - listed in AllowedTools: allowed (a person chose it in configuration);
    ///  - AllowedTools empty and the server marks it read-only: allowed;
    ///  - everything else: blocked.
    /// </summary>
    public static (bool Allowed, string Reason) Decide(IReadOnlyCollection<string> allowedTools, string toolName, bool? readOnlyHint)
    {
        if (allowedTools.Count > 0)
        {
            return allowedTools.Contains(toolName, StringComparer.OrdinalIgnoreCase)
                ? (true, "listed in AllowedTools")
                : (false, "not listed in AllowedTools");
        }

        return readOnlyHint == true
            ? (true, "server marks it read-only")
            : (false, "may change things (not marked read-only); add it to AllowedTools to allow it");
    }

    private static McpToolInfo Describe(string server, McpClientServerSettings settings, McpClientTool tool)
    {
        var readOnly = tool.ProtocolTool.Annotations?.ReadOnlyHint;
        var (allowed, reason) = Decide(settings.AllowedTools, tool.Name, readOnly);

        return new McpToolInfo(server, tool.Name, tool.Description, readOnly == true, allowed, reason);
    }

    private async Task<McpClient?> ConnectAsync(string name, McpClientServerSettings settings, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);

        try
        {
            if (_clients.TryGetValue(name, out var existing))
            {
                return existing;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, _options.ConnectTimeoutSeconds)));

            try
            {
                // "initialize": client and server exchange protocol version and capabilities.
                var client = await McpClient.CreateAsync(
                    CreateTransport(name, settings),
                    new McpClientOptions
                    {
                        ClientInfo = new ModelContextProtocol.Protocol.Implementation { Name = "DocumentRAG", Version = "1.0.0" }
                    },
                    _loggerFactory,
                    timeout.Token);

                _clients[name] = client;
                _errors.TryRemove(name, out _);

                _logger.LogInformation(
                    "MCP: connected to '{Server}' ({Implementation} {Version}).",
                    name, client.ServerInfo?.Name, client.ServerInfo?.Version);

                return client;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                var message = timeout.IsCancellationRequested
                    ? $"No answer within {_options.ConnectTimeoutSeconds} s."
                    : ex.Message;

                _errors[name] = message;
                _logger.LogWarning(ex, "MCP: could not connect to '{Server}': {Message}", name, message);
                return null;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private IClientTransport CreateTransport(string name, McpClientServerSettings settings)
    {
        if (string.Equals(settings.Transport, "http", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(settings.Url))
            {
                throw new InvalidOperationException($"Mcp:Clients:{name}:Url is required for the http transport.");
            }

            return new HttpClientTransport(new HttpClientTransportOptions
            {
                Name = name,
                Endpoint = new Uri(settings.Url),
                AdditionalHeaders = settings.Headers
            }, _loggerFactory);
        }

        if (string.IsNullOrWhiteSpace(settings.Command))
        {
            throw new InvalidOperationException($"Mcp:Clients:{name}:Command is required for the stdio transport.");
        }

        // stdio: we start the server as a child process and talk JSON-RPC over its stdin/stdout.
        // %USERPROFILE% and {ContentRoot} in arguments are expanded, so settings stay portable.
        return new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = name,
            Command = settings.Command,
            Arguments = settings.Arguments.Select(Expand).ToList(),
            EnvironmentVariables = settings.Environment.ToDictionary(e => e.Key, e => (string?)Expand(e.Value)),
            WorkingDirectory = _environment.ContentRootPath
        }, _loggerFactory);
    }

    private string Expand(string value)
    {
        return Environment.ExpandEnvironmentVariables(value.Replace("{ContentRoot}", _environment.ContentRootPath));
    }

    private string? ErrorOf(string name)
    {
        return _errors.TryGetValue(name, out var error) ? error : null;
    }

    /// <summary>A connection that broke: drop it, so the next request reconnects.</summary>
    private async Task ForgetAsync(string name, Exception ex)
    {
        _logger.LogWarning(ex, "MCP: lost '{Server}'; will reconnect on next use.", name);

        await _lock.WaitAsync();

        try
        {
            if (_clients.Remove(name, out var client))
            {
                await client.DisposeAsync();
            }

            _errors[name] = ex.Message;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients.Values)
        {
            try
            {
                await client.DisposeAsync(); // also stops stdio child processes
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "MCP: error while closing a client.");
            }
        }

        _clients.Clear();
    }
}
