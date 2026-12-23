using System.Reflection;
using System.Text.Json;
using Anthropic;
using DocumentRAG.Models.Options;
using DocumentRAG.Services;
using DocumentRAG.Services.Agents;
using DocumentRAG.Services.FlowPilot;
using DocumentRAG.Services.Mcp;
using DocumentRAG.Services.Observability;
using DocumentRAG.Services.Interfaces;
using DocumentRAG.Services.SemanticKernel;
using Microsoft.SemanticKernel;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

try
{
    var builder = WebApplication.CreateBuilder(args);

    // ---------------- Configuration ----------------
    builder.Services.Configure<RagOptions>(builder.Configuration.GetSection(RagOptions.SectionName));
    builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection(LlmOptions.SectionName));
    builder.Services.Configure<QdrantOptions>(builder.Configuration.GetSection(QdrantOptions.SectionName));
    builder.Services.Configure<CrossEncoderOptions>(builder.Configuration.GetSection(CrossEncoderOptions.SectionName));

    var llmOptions = builder.Configuration.GetSection(LlmOptions.SectionName).Get<LlmOptions>() ?? new LlmOptions();
    var qdrantOptions = builder.Configuration.GetSection(QdrantOptions.SectionName).Get<QdrantOptions>() ?? new QdrantOptions();
    var crossEncoderOptions = builder.Configuration.GetSection(CrossEncoderOptions.SectionName).Get<CrossEncoderOptions>() ?? new CrossEncoderOptions();

    ValidateProvider(llmOptions.Provider, "Llm:Provider");
    ValidateProvider(llmOptions.JudgeProvider, "Llm:JudgeProvider");

    builder.Services.AddControllers();

    // ---------------- Observability (Stage 9): OpenTelemetry traces, metrics, logs ----------------
    builder.AddDocumentRagTelemetry();

    // ---------------- Infrastructure clients ----------------
    builder.Services.AddHttpClient<IQdrantService, QdrantService>(client =>
    {
        client.BaseAddress = new Uri(qdrantOptions.BaseUrl);
        client.Timeout = TimeSpan.FromSeconds(qdrantOptions.TimeoutSeconds);
    });

    builder.Services.AddHttpClient<IEmbeddingService, OllamaEmbeddingService>(client =>
    {
        client.BaseAddress = new Uri(llmOptions.Ollama.BaseUrl);
        client.Timeout = TimeSpan.FromSeconds(llmOptions.Ollama.TimeoutSeconds);
    });

    builder.Services.AddHttpClient<ICrossEncoderService, CrossEncoderService>(client =>
    {
        client.BaseAddress = new Uri(crossEncoderOptions.BaseUrl);
        // Short timeout: on failure the router falls back to fused order instead of hanging the request.
        client.Timeout = TimeSpan.FromSeconds(crossEncoderOptions.TimeoutSeconds);
    });

    builder.Services.AddHttpClient("health", client => client.Timeout = TimeSpan.FromSeconds(5));

    // ---------------- LLM providers ----------------
    // Ollama (local Gemma 3) and Claude are both registered; configuration selects which one
    // serves generation/rewriting/LLM-reranking (Llm:Provider) and which one judges
    // evaluations (Llm:JudgeProvider).
    builder.Services.AddHttpClient<OllamaChatService>(client =>
    {
        client.BaseAddress = new Uri(llmOptions.Ollama.BaseUrl);
        client.Timeout = TimeSpan.FromSeconds(llmOptions.Ollama.TimeoutSeconds);
    });

    // Created lazily: an API key is only required when Claude is actually selected.
    builder.Services.AddSingleton(sp =>
    {
        var claude = sp.GetRequiredService<IOptions<LlmOptions>>().Value.Claude;

        var apiKey = string.IsNullOrWhiteSpace(claude.ApiKey)
            ? Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")
            : claude.ApiKey;

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "Claude provider selected but no API key found. Set ANTHROPIC_API_KEY or Llm:Claude:ApiKey (user-secrets).");
        }

        return new AnthropicClient
        {
            ApiKey = apiKey,
            Timeout = TimeSpan.FromSeconds(claude.TimeoutSeconds)
        };
    });

    builder.Services.AddScoped<ClaudeChatService>();

    builder.Services.AddKeyedScoped<IChatCompletionService>(
        LlmProviders.Ollama, (sp, _) => sp.GetRequiredService<OllamaChatService>());

    builder.Services.AddKeyedScoped<IChatCompletionService>(
        LlmProviders.Claude, (sp, _) => sp.GetRequiredService<ClaudeChatService>());

    builder.Services.AddScoped<IChatCompletionService>(sp =>
        sp.GetRequiredKeyedService<IChatCompletionService>(
            sp.GetRequiredService<IOptions<LlmOptions>>().Value.Provider));

    builder.Services.AddKeyedScoped<IChatCompletionService>(
        LlmProviders.JudgeKey,
        (sp, _) => sp.GetRequiredKeyedService<IChatCompletionService>(
            sp.GetRequiredService<IOptions<LlmOptions>>().Value.JudgeProvider));

    // ---------------- RAG pipeline ----------------
    builder.Services.AddScoped<IQueryRewritingService, QueryRewritingService>();
    builder.Services.AddScoped<IHybridSearchService, HybridSearchService>();
    builder.Services.AddScoped<IRerankingService, RerankingService>();
    builder.Services.AddScoped<RerankerRouter>();
    builder.Services.AddScoped<RetrievalPipeline>();

    // ---------------- Semantic Kernel (Section 6) ----------------
    // The kernel = AI services (chat model) + plugins (functions) + filters, all from DI.
    builder.Services.Configure<SemanticKernelOptions>(builder.Configuration.GetSection(SemanticKernelOptions.SectionName));

    var skOptions = builder.Configuration.GetSection(SemanticKernelOptions.SectionName).Get<SemanticKernelOptions>() ?? new SemanticKernelOptions();

    // Ollama speaks the OpenAI API at /v1, so SK's stable OpenAI connector drives the
    // local model, including tool calling.
    // An explicit OpenAIClient so the network timeout follows Llm:Ollama:TimeoutSeconds
    // (the connector's default is 100 s, too short for a local model on CPU).
    builder.Services.AddOpenAIChatCompletion(
        modelId: string.IsNullOrWhiteSpace(skOptions.ModelId) ? llmOptions.Ollama.ChatModel : skOptions.ModelId,
        openAIClient: new OpenAI.OpenAIClient(
            new System.ClientModel.ApiKeyCredential(skOptions.ApiKey),
            new OpenAI.OpenAIClientOptions
            {
                Endpoint = new Uri(skOptions.Endpoint),
                NetworkTimeout = TimeSpan.FromSeconds(llmOptions.Ollama.TimeoutSeconds)
            }));

    // Per-request state shared by the plugin, the filter and the service.
    builder.Services.AddScoped<AgentTrace>();
    builder.Services.AddScoped<DocumentSearchPlugin>();

    // Native-function plugin: created per request so it can use scoped services
    // (RetrievalPipeline, AgentTrace).
    builder.Services.AddScoped<KernelPlugin>(sp =>
        KernelPluginFactory.CreateFromObject(sp.GetRequiredService<DocumentSearchPlugin>(), DocumentSearchPlugin.PluginName));

    // Prompt-function plugin: Prompts/DocumentPrompts/<Function>/{skprompt.txt, config.json}.
    builder.Services.AddSingleton<KernelPlugin>(sp =>
    {
        var directory = Path.Combine(
            sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath,
            skOptions.PromptsDirectory,
            SemanticKernelRagService.PromptPluginName);

        // A bare Kernel is only used to parse the files. Do NOT pass `sp` here: a kernel
        // built from DI resolves every KernelPlugin, including this one -> deadlock.
        return new Kernel().CreatePluginFromPromptDirectory(directory, SemanticKernelRagService.PromptPluginName);
    });

    // Filters are picked up by the kernel from DI.
    builder.Services.AddScoped<IAutoFunctionInvocationFilter, ToolCallTraceFilter>();

    builder.Services.AddKernel();
    builder.Services.AddScoped<SemanticKernelRagService>();

    // ---------------- AI agents (Stage 7) ----------------
    builder.Services.AddAgents(builder.Configuration, llmOptions, skOptions);

    // ---------------- FlowPilot-lite: JWT login + the Procurement app integration ----------------
    builder.Services.AddFlowPilot(builder.Configuration, builder.Environment);

    // ---------------- MCP (Stage 8): server at /mcp + client for external MCP servers ----------------
    builder.Services.AddDocumentMcp(builder.Configuration);

    // ---------------- Latency ----------------
    builder.Services.AddMemoryCache();
    builder.Services.AddSingleton<SearchResponseCache>();
    builder.Services.AddHostedService<OllamaWarmupService>();

    // ---------------- Ingestion ----------------
    builder.Services.AddScoped<IOcrService, TesseractOcrService>();
    builder.Services.AddScoped<IDocumentHashService, DocumentHashService>();
    builder.Services.AddScoped<IPdfTextExtractor, PdfTextExtractor>();
    builder.Services.AddScoped<ITextChunker, TextChunker>();

    // ---------------- Evaluation ----------------
    builder.Services.AddScoped<IEvaluationService, EvaluationService>();
    builder.Services.AddScoped<IRetrievalEvaluationService, RetrievalEvaluationService>();
    builder.Services.AddScoped<IAnswerRelevanceEvaluationService, AnswerRelevanceEvaluationService>();
    builder.Services.AddScoped<IFaithfulnessEvaluationService, FaithfulnessEvaluationService>();
    builder.Services.AddSingleton<EvaluationFailureAnalyzer>();

    // ---------------- Health checks ----------------
    builder.Services.AddHealthChecks()
        .AddTypeActivatedCheck<UrlHealthCheck>(
            "qdrant", HealthStatus.Unhealthy, ["ready"],
            new Uri(new Uri(qdrantOptions.BaseUrl), "readyz").ToString())
        .AddTypeActivatedCheck<UrlHealthCheck>(
            "ollama", HealthStatus.Unhealthy, ["ready"],
            new Uri(new Uri(llmOptions.Ollama.BaseUrl), "api/tags").ToString())
        // Cross-Encoder is optional: the pipeline falls back without it, so report Degraded.
        .AddTypeActivatedCheck<UrlHealthCheck>(
            "cross-encoder", HealthStatus.Degraded, ["ready"],
            new Uri(new Uri(crossEncoderOptions.BaseUrl), "health").ToString());

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();

    var app = builder.Build();

    await app.InitializeFlowPilotAsync();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseTraceIdHeader();
    app.UseHttpsRedirection();
    app.UseRateLimiter();
    // Who are you (reads the JWT), then: may you do this ([Authorize]).
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();
    app.MapDocumentMcp();

    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        ResponseWriter = async (context, report) =>
        {
            context.Response.ContentType = "application/json";

            await context.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                status = report.Status.ToString(),
                checks = report.Entries.ToDictionary(
                    e => e.Key,
                    e => new { status = e.Value.Status.ToString(), e.Value.Description })
            }));
        }
    });

    await app.RunAsync();
}
catch (ReflectionTypeLoadException ex)
{
    Console.WriteLine("===== REFLECTION TYPE LOAD ERROR =====");

    foreach (var error in ex.LoaderExceptions)
    {
        Console.WriteLine(error?.ToString());
        Console.WriteLine("--------------------------------");
    }

    throw;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Console.WriteLine(ex.ToString());
    throw;
}

static void ValidateProvider(string provider, string setting)
{
    if (provider is not (LlmProviders.Ollama or LlmProviders.Claude))
    {
        throw new InvalidOperationException(
            $"{setting} must be '{LlmProviders.Ollama}' or '{LlmProviders.Claude}', got '{provider}'.");
    }
}

// Lets the xUnit project host the real app in-process (WebApplicationFactory<Program>).
public partial class Program;
