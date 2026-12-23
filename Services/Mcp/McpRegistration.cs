using DocumentRAG.Models.Options;
using ModelContextProtocol.Protocol;

namespace DocumentRAG.Services.Mcp;

/// <summary>Stage 8: both halves of MCP, registered in one place.</summary>
public static class McpRegistration
{
    public static IServiceCollection AddDocumentMcp(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<McpOptions>(configuration.GetSection(McpOptions.SectionName));

        // ---- Server: this app's documents, offered to any MCP host ----
        // Streamable HTTP, stateless: every POST /mcp is a normal HTTP request with its own DI scope,
        // so tools get the same scoped services (RetrievalPipeline, ...) as the controllers.
        services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = "documentrag", Version = "1.0.0" };
                options.ServerInstructions =
                    "Company policy documents (HR, leave, remote work, IT security, travel, expenses). " +
                    "Use search_documents for any policy question and cite the [n] passages.";
            })
            .WithHttpTransport(options => options.Stateless = true)
            // Static classes cannot be generic arguments (WithTools<T>), so pass the types.
            .WithTools([typeof(DocumentMcpTools)])
            .WithResources([typeof(DocumentMcpResources)])
            .WithPrompts([typeof(DocumentMcpPrompts)]);

        // ---- Client: tools from other MCP servers, for the MCP agent ----
        services.AddSingleton<McpClientHub>();
        services.AddScoped<McpAgent>();

        return services;
    }

    public static WebApplication MapDocumentMcp(this WebApplication app)
    {
        var server = app.Configuration.GetSection(McpOptions.SectionName).Get<McpOptions>()?.Server ?? new McpServerSettings();

        if (!server.Enabled)
        {
            return app;
        }

        var endpoint = app.MapMcp(server.Path);

        // Same JWT as FlowPilot. Off in Development, so `claude mcp add ... http://localhost:5017/mcp` just works.
        if (server.RequireAuthorization)
        {
            endpoint.RequireAuthorization();
        }

        return app;
    }
}
