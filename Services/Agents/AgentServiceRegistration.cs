using System.ClientModel;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Observability;
using Microsoft.Extensions.AI;

namespace DocumentRAG.Services.Agents;

public static class AgentServiceRegistration
{
    /// <summary>Stage 7: registers everything the agents need, in one place.</summary>
    public static IServiceCollection AddAgents(
        this IServiceCollection services,
        IConfiguration configuration,
        LlmOptions llm,
        SemanticKernelOptions sk)
    {
        services.Configure<AgentOptions>(configuration.GetSection(AgentOptions.SectionName));
        services.Configure<FileAgentOptions>(configuration.GetSection("FileAgent"));

        // ---- The chat client with built-in tool calling (topics 7.4 and 7.9) ----
        // Same Ollama endpoint as Semantic Kernel. It is NOT registered as IChatClient,
        // otherwise Semantic Kernel would pick it up from DI too.
        var clientOptions = new OpenAI.OpenAIClientOptions();
        clientOptions.Endpoint = new Uri(sk.Endpoint);
        clientOptions.NetworkTimeout = TimeSpan.FromSeconds(llm.Ollama.TimeoutSeconds);

        var openAiClient = new OpenAI.OpenAIClient(new ApiKeyCredential(sk.ApiKey), clientOptions);

        var model = sk.ModelId;

        if (string.IsNullOrWhiteSpace(model))
        {
            model = llm.Ollama.ChatModel;
        }

        // Stage 9: Microsoft.Extensions.AI's built-in OpenTelemetry layer: one "chat <model>" span per call
        // with the gen_ai.* attributes (model, token usage, finish reason). EnableSensitiveData stays FALSE:
        // true would put every prompt and answer into the trace.
        IChatClient client = openAiClient.GetChatClient(model).AsIChatClient()
            .AsBuilder()
            .UseOpenTelemetry(sourceName: Telemetry.GenAiSourceName, configure: otel => otel.EnableSensitiveData = false)
            .Build();

        // ---- Shared by all requests (singleton) ----
        services.AddSingleton<ApprovalStore>();
        services.AddSingleton<AgentMemoryStore>();
        services.AddSingleton<AgentSessionStore>();
        services.AddSingleton<WorkflowStore>();
        services.AddHostedService<WorkflowRunner>();

        // ---- New for every request (scoped): own diary, own budget ----
        services.AddScoped<AgentRun>();
        services.AddScoped<AgentLlm>();
        services.AddScoped<AgentChatClient>(serviceProvider =>
        {
            var run = serviceProvider.GetRequiredService<AgentRun>();
            return new AgentChatClient(client, run);
        });
        services.AddScoped<IAgentToolSource, AgentTools>();
        services.AddScoped<PassageGrader>();
        services.AddScoped<AgentToolbox>();
        services.AddScoped<AgentWriter>();

        // ---- The agents, one per topic ----
        services.AddScoped<SimpleAgent>();          // 7.1
        services.AddScoped<ReActAgent>();           // 7.2
        services.AddScoped<PlanningAgent>();        // 7.3
        services.AddScoped<ToolCallingAgent>();     // 7.4
        services.AddScoped<MemoryAgent>();          // 7.5
        services.AddScoped<AutonomousAgent>();      // 7.6
        services.AddScoped<AgenticRagAgent>();      // 7.7
        services.AddScoped<MultiAgentTeam>();       // 7.8
        services.AddScoped<AgentFrameworkService>(); // 7.9

        // ---- The front door: one endpoint that picks the right agent ----
        services.AddSingleton<ChatHistoryStore>();
        services.AddScoped<ChatRouter>();

        // ---- 7.10 File assistant: real tools on this computer's folders ----
        services.AddSingleton<FileMoveStore>();
        services.AddScoped<FileTools>();
        services.AddScoped<FileAgent>();

        return services;
    }
}
