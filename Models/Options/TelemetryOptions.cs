namespace DocumentRAG.Models.Options;

/// <summary>Stage 9: OpenTelemetry. Where traces, metrics and logs go.</summary>
public class TelemetryOptions
{
    public const string SectionName = "Telemetry";

    public bool Enabled { get; set; } = true;

    /// <summary>service.name on every span: how a backend tells DocumentRAG from ProcurementDemo.</summary>
    public string ServiceName { get; set; } = "DocumentRAG";

    /// <summary>1.0 = keep every trace. 0.1 = keep 1 in 10 (busy production systems). Children follow the parent's choice.</summary>
    public double SamplingRatio { get; set; } = 1.0;

    public ConsoleTelemetryOptions Console { get; set; } = new ConsoleTelemetryOptions();

    /// <summary>OTLP endpoint of a collector or backend (Jaeger, Aspire Dashboard...), e.g. http://localhost:4317. Empty = off.</summary>
    public string? OtlpEndpoint { get; set; }

    public InMemoryTelemetryOptions InMemory { get; set; } = new InMemoryTelemetryOptions();
}

public class ConsoleTelemetryOptions
{
    /// <summary>Print every finished span to the console. Verbose: for learning and debugging.</summary>
    public bool Traces { get; set; }

    public bool Metrics { get; set; }
}

public class InMemoryTelemetryOptions
{
    /// <summary>Keep recent traces in memory for the /telemetry viewer (Development only).</summary>
    public bool Enabled { get; set; } = true;

    public int MaxTraces { get; set; } = 200;
}
