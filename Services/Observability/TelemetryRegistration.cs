using System.Diagnostics;
using DocumentRAG.Models.Options;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace DocumentRAG.Services.Observability;

/// <summary>
/// Stage 9: OpenTelemetry in one place.
///
///   our code / libraries ──(ActivitySource, Meter, ILogger)──▶ OpenTelemetry SDK
///        ──▶ processors (SensitiveDataProcessor first) ──▶ exporters (in-memory viewer, console, OTLP)
/// </summary>
public static class TelemetryRegistration
{
    /// <summary>Spans from these libraries are collected too.</summary>
    private static readonly string[] LibrarySources =
    [
        "Experimental.ModelContextProtocol",   // MCP SDK: tools/call, tools/list...
        "Microsoft.SemanticKernel*",           // Semantic Kernel (Section 6)
        "Experimental.Microsoft.Agents.AI*",   // Microsoft Agent Framework
    ];

    public static WebApplicationBuilder AddDocumentRagTelemetry(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<TelemetryOptions>(builder.Configuration.GetSection(TelemetryOptions.SectionName));

        var options = builder.Configuration.GetSection(TelemetryOptions.SectionName).Get<TelemetryOptions>() ?? new TelemetryOptions();

        if (!options.Enabled)
        {
            return builder;
        }

        var store = new InMemoryTelemetryStore(options.InMemory.MaxTraces);
        builder.Services.AddSingleton(store);

        var inMemory = options.InMemory.Enabled && builder.Environment.IsDevelopment();
        var otlp = string.IsNullOrWhiteSpace(options.OtlpEndpoint) ? null : new Uri(options.OtlpEndpoint);

        // Semantic Kernel's gen_ai spans. The "...Sensitive" switch (prompts in traces) is NOT set.
        AppContext.SetSwitch("Microsoft.SemanticKernel.Experimental.GenAI.EnableOTelDiagnostics", true);

        builder.Services.AddOpenTelemetry()
            // Resource = "who is sending": attached to every span, metric and log.
            .ConfigureResource(resource => resource
                .AddService(options.ServiceName, serviceVersion: "1.0.0")
                .AddAttributes([new KeyValuePair<string, object>("deployment.environment.name", builder.Environment.EnvironmentName)]))

            // ---------------- Traces ----------------
            .WithTracing(tracing =>
            {
                // Parent-based: if the caller (e.g. FlowPilot calling ProcurementDemo) kept a trace,
                // this app keeps its part too, so traces are never half-recorded.
                tracing.SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(Math.Clamp(options.SamplingRatio, 0, 1))));

                tracing.AddSource(Telemetry.SourceName, Telemetry.GenAiSourceName);
                tracing.AddSource(LibrarySources);

                tracing.AddAspNetCoreInstrumentation(aspNet =>
                {
                    // Exception messages can contain anything: only our type-only RecordError is used.
                    aspNet.RecordException = false;

                    // The viewer and health checks would drown the interesting traces.
                    aspNet.Filter = context =>
                        !context.Request.Path.StartsWithSegments("/telemetry")
                        && !context.Request.Path.StartsWithSegments("/health");
                });

                tracing.AddHttpClientInstrumentation(http =>
                {
                    http.RecordException = false;

                    // Do not trace the exporter's own calls to the backend.
                    http.FilterHttpRequestMessage = request =>
                        otlp == null || request.RequestUri == null || request.RequestUri.Port != otlp.Port;
                });

                // ORDER MATTERS: processors run in the order added. Clean first, then export.
                tracing.AddProcessor(new SensitiveDataProcessor());

                if (inMemory)
                {
                    tracing.AddProcessor(new SimpleActivityExportProcessor(new InMemorySpanExporter(store)));
                }

                if (options.Console.Traces)
                {
                    tracing.AddConsoleExporter();
                }

                if (otlp != null)
                {
                    tracing.AddOtlpExporter(exporter => exporter.Endpoint = otlp);
                }
            })

            // ---------------- Metrics ----------------
            .WithMetrics(metrics =>
            {
                metrics.AddMeter(Telemetry.SourceName, Telemetry.GenAiSourceName);
                metrics.AddAspNetCoreInstrumentation();   // http.server.request.duration ...
                metrics.AddHttpClientInstrumentation();   // http.client.request.duration ...

                if (inMemory)
                {
                    metrics.AddReader(new PeriodicExportingMetricReader(new InMemoryMetricExporter(store), exportIntervalMilliseconds: 5000));
                }

                if (options.Console.Metrics)
                {
                    metrics.AddConsoleExporter();
                }

                if (otlp != null)
                {
                    metrics.AddOtlpExporter(exporter => exporter.Endpoint = otlp);
                }
            })

            // ---------------- Logs ----------------
            // ILogger lines get the trace id and span id of the span they were written in,
            // so a backend can show "the logs of this trace".
            .WithLogging(logging =>
            {
                logging.AddProcessor(new SensitiveLogProcessor());

                if (inMemory)
                {
                    logging.AddProcessor(new SimpleLogRecordExportProcessor(new InMemoryLogExporter(store)));
                }

                if (otlp != null)
                {
                    logging.AddOtlpExporter(exporter => exporter.Endpoint = otlp);
                }
            }, logOptions =>
            {
                logOptions.IncludeFormattedMessage = false; // the template only (see SensitiveLogProcessor)
                logOptions.IncludeScopes = false;
            });

        return builder;
    }

    /// <summary>
    /// Every response carries X-Trace-Id. A user who reports "it failed" can send this id, and the whole
    /// request (both apps, every LLM and tool call) is found with it.
    /// </summary>
    public static WebApplication UseTraceIdHeader(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            var traceId = Activity.Current?.TraceId.ToHexString();

            if (traceId != null)
            {
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers["X-Trace-Id"] = traceId;
                    return Task.CompletedTask;
                });
            }

            await next();
        });

        return app;
    }
}
