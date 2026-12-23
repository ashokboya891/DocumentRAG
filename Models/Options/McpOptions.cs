namespace DocumentRAG.Models.Options;

/// <summary>
/// Stage 8: Model Context Protocol (MCP).
///  - Server: this app OFFERS its document search to any MCP host (Claude Code, Claude Desktop, VS Code...).
///  - Clients: this app's agent USES tools from other MCP servers (filesystem, GitHub, ...).
/// </summary>
public class McpOptions
{
    public const string SectionName = "Mcp";

    public McpServerSettings Server { get; set; } = new McpServerSettings();

    /// <summary>External MCP servers the MCP agent may connect to, by name.</summary>
    public Dictionary<string, McpClientServerSettings> Clients { get; set; } = new Dictionary<string, McpClientServerSettings>();

    /// <summary>A tool result longer than this is cut, so one tool cannot flood the model's context.</summary>
    public int MaxToolResultChars { get; set; } = 6000;

    /// <summary>How long connecting to one external server (and listing its tools) may take.</summary>
    public int ConnectTimeoutSeconds { get; set; } = 60;
}

public class McpServerSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>The Streamable HTTP endpoint, e.g. http://localhost:5017/mcp.</summary>
    public string Path { get; set; } = "/mcp";

    /// <summary>
    /// True: the caller needs a FlowPilot JWT (Authorization: Bearer ...).
    /// Development turns it off so a local host can connect without a token.
    /// </summary>
    public bool RequireAuthorization { get; set; } = true;
}

public class McpClientServerSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>"stdio" (start a local process) or "http" (connect to a URL).</summary>
    public string Transport { get; set; } = "stdio";

    // ---- stdio ----
    public string? Command { get; set; }
    public List<string> Arguments { get; set; } = new List<string>();
    public Dictionary<string, string> Environment { get; set; } = new Dictionary<string, string>();

    // ---- http ----
    public string? Url { get; set; }
    public Dictionary<string, string> Headers { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// The tools the agent may call. Empty = only the tools the server marks read-only
    /// (annotation readOnlyHint = true). A tool that can change things must be listed here on purpose.
    /// </summary>
    public List<string> AllowedTools { get; set; } = new List<string>();
}
