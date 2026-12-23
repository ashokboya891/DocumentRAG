using System.Diagnostics;
using System.Diagnostics.Metrics;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ProcurementDemo.Services;

/// <summary>
/// The Procurement app's side of distributed tracing.
///
/// FlowPilot's HttpClient sends a "traceparent" header with every call
/// (00-{trace id}-{parent span id}-01). ASP.NET Core's instrumentation reads it, so this app's spans
/// get the SAME trace id and become children of FlowPilot's call: one trace across both apps.
/// The webhook back to FlowPilot carries the header the other way.
/// </summary>
public static class ProcurementTelemetry
{
    public const string SourceName = "ProcurementDemo";

    public static readonly ActivitySource Source = new ActivitySource(SourceName, "1.0.0");
    public static readonly Meter Meter = new Meter(SourceName, "1.0.0");

    /// <summary>Workflow decisions, by stage, decision type and outcome (applied, replayed, stale, forbidden...).</summary>
    public static readonly Counter<long> Decisions =
        Meter.CreateCounter<long>("procurement.decisions", "{decision}", "Decision attempts, by stage, decision and outcome.");

    public static WebApplicationBuilder AddProcurementTelemetry(this WebApplicationBuilder builder)
    {
        var section = builder.Configuration.GetSection("Telemetry");

        if (!section.GetValue("Enabled", true))
        {
            return builder;
        }

        var otlpText = section["OtlpEndpoint"];
        var otlp = string.IsNullOrWhiteSpace(otlpText) ? null : new Uri(otlpText);
        var consoleTraces = section.GetValue("Console:Traces", false);

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(section["ServiceName"] ?? "ProcurementDemo", serviceVersion: "1.0.0"))
            .WithTracing(tracing =>
            {
                // Follow the caller's sampling decision (FlowPilot), so a trace is either whole or absent.
                tracing.SetSampler(new ParentBasedSampler(new AlwaysOnSampler()));
                tracing.AddSource(SourceName);

                // No exception messages and no headers are recorded; query strings are redacted by default.
                tracing.AddAspNetCoreInstrumentation(options =>
                {
                    options.RecordException = false;
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/swagger");
                });
                tracing.AddHttpClientInstrumentation(options => options.RecordException = false);

                if (consoleTraces)
                {
                    tracing.AddConsoleExporter();
                }

                if (otlp != null)
                {
                    tracing.AddOtlpExporter(exporter => exporter.Endpoint = otlp);
                }
            })
            .WithMetrics(metrics =>
            {
                metrics.AddMeter(SourceName);
                metrics.AddAspNetCoreInstrumentation();
                metrics.AddHttpClientInstrumentation();

                if (otlp != null)
                {
                    metrics.AddOtlpExporter(exporter => exporter.Endpoint = otlp);
                }
            });

        return builder;
    }

    /// <summary>Every response carries X-Trace-Id: the same id FlowPilot shows for the same request.</summary>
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
