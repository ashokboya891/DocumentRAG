using System.Collections.Concurrent;
using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;

namespace DocumentRAG.Services.Observability;

public record SpanEventRecord(string Name, DateTimeOffset Timestamp, Dictionary<string, string?> Attributes);

/// <summary>One finished span, copied out of the Activity (which is reused/garbage once exported).</summary>
public record SpanRecord(
    string TraceId,
    string SpanId,
    string? ParentSpanId,
    string Name,
    string Source,
    string Kind,
    DateTimeOffset Start,
    double DurationMs,
    string Status,
    string? StatusDescription,
    Dictionary<string, string?> Attributes,
    List<SpanEventRecord> Events,
    List<string> LinkedTraceIds);

/// <summary>A log line, as its TEMPLATE ("Ollama {Model}: ..."), with the trace it was written in.</summary>
public record LogRecordEntry(string? TraceId, string? SpanId, DateTimeOffset Timestamp, string Level, string Category, string Message);

public record MetricPointRecord(string Tags, double? Sum, long? Count, double? Min, double? Max, double? Last);

public record MetricRecord(string Name, string? Unit, string? Description, string Type, List<MetricPointRecord> Points);

public record TraceSummary(
    string TraceId,
    string RootName,
    DateTimeOffset Start,
    double DurationMs,
    int SpanCount,
    int ErrorCount,
    string? SlowestSpan,
    double SlowestSpanMs);

/// <summary>
/// The no-install trace viewer's memory: the last N traces (spans + logs) and the latest metric values.
/// Fed by the three exporters below. Development only: it is a learning tool, not a backend.
/// </summary>
public class InMemoryTelemetryStore
{
    private const int MaxSpansPerTrace = 500;
    private const int MaxLogsPerTrace = 200;

    private readonly int _maxTraces;
    private readonly ConcurrentDictionary<string, TraceBucket> _traces = new ConcurrentDictionary<string, TraceBucket>();
    private readonly ConcurrentQueue<string> _order = new ConcurrentQueue<string>();
    private volatile List<MetricRecord> _metrics = new List<MetricRecord>();

    public InMemoryTelemetryStore(int maxTraces = 200)
    {
        _maxTraces = Math.Max(10, maxTraces);
    }

    private sealed class TraceBucket
    {
        public readonly List<SpanRecord> Spans = new List<SpanRecord>();
        public readonly List<LogRecordEntry> Logs = new List<LogRecordEntry>();
    }

    // ---------------- Writing (exporters) ----------------

    public void AddSpan(Activity activity)
    {
        var record = new SpanRecord(
            activity.TraceId.ToHexString(),
            activity.SpanId.ToHexString(),
            activity.ParentSpanId == default ? null : activity.ParentSpanId.ToHexString(),
            activity.DisplayName,
            activity.Source.Name,
            activity.Kind.ToString(),
            activity.StartTimeUtc,
            Math.Round(activity.Duration.TotalMilliseconds, 2),
            activity.Status.ToString(),
            activity.StatusDescription,
            activity.TagObjects.ToDictionary(t => t.Key, t => Format(t.Value)),
            activity.Events.Select(e => new SpanEventRecord(
                e.Name,
                e.Timestamp,
                // Defence in depth for the viewer: never show exception messages or stack traces.
                e.Tags.Where(t => t.Key is not ("exception.message" or "exception.stacktrace"))
                      .ToDictionary(t => t.Key, t => Format(t.Value)))).ToList(),
            activity.Links.Select(l => l.Context.TraceId.ToHexString()).ToList());

        var bucket = Bucket(record.TraceId);

        lock (bucket)
        {
            if (bucket.Spans.Count < MaxSpansPerTrace)
            {
                bucket.Spans.Add(record);
            }
        }
    }

    public void AddLog(LogRecord log)
    {
        var traceId = log.TraceId == default ? null : log.TraceId.ToHexString();
        var entry = new LogRecordEntry(
            traceId,
            log.SpanId == default ? null : log.SpanId.ToHexString(),
            log.Timestamp,
            log.LogLevel.ToString(),
            log.CategoryName ?? "",
            // The template, not the formatted text: "Retrieval: query '{Query}'" never shows the query.
            log.Body ?? log.FormattedMessage ?? "");

        var bucket = Bucket(traceId ?? "no-trace");

        lock (bucket)
        {
            if (bucket.Logs.Count < MaxLogsPerTrace)
            {
                bucket.Logs.Add(entry);
            }
        }
    }

    public void SetMetrics(List<MetricRecord> metrics)
    {
        _metrics = metrics;
    }

    public void Clear()
    {
        _traces.Clear();

        while (_order.TryDequeue(out _))
        {
        }
    }

    // ---------------- Reading (the /telemetry endpoints) ----------------

    public IReadOnlyList<TraceSummary> Traces(int limit)
    {
        var result = new List<TraceSummary>();

        foreach (var (traceId, bucket) in _traces)
        {
            List<SpanRecord> spans;

            lock (bucket)
            {
                spans = new List<SpanRecord>(bucket.Spans);
            }

            if (spans.Count == 0)
            {
                continue;
            }

            var spanIds = spans.Select(s => s.SpanId).ToHashSet();
            var root = spans.FirstOrDefault(s => s.ParentSpanId == null || !spanIds.Contains(s.ParentSpanId))
                       ?? spans.OrderBy(s => s.Start).First();
            var start = spans.Min(s => s.Start);
            var end = spans.Max(s => s.Start.AddMilliseconds(s.DurationMs));
            var slowest = spans.Where(s => !ReferenceEquals(s, root)).OrderByDescending(s => s.DurationMs).FirstOrDefault();

            result.Add(new TraceSummary(
                traceId,
                root.Name,
                start,
                Math.Round((end - start).TotalMilliseconds, 2),
                spans.Count,
                spans.Count(s => s.Status == nameof(ActivityStatusCode.Error)),
                slowest?.Name,
                slowest?.DurationMs ?? 0));
        }

        return result.OrderByDescending(t => t.Start).Take(Math.Clamp(limit, 1, 500)).ToList();
    }

    public (List<SpanRecord> Spans, List<LogRecordEntry> Logs)? Trace(string traceId)
    {
        if (!_traces.TryGetValue(traceId, out var bucket))
        {
            return null;
        }

        lock (bucket)
        {
            return (bucket.Spans.OrderBy(s => s.Start).ToList(), bucket.Logs.OrderBy(l => l.Timestamp).ToList());
        }
    }

    /// <summary>Slowest spans across all kept traces; namePrefix e.g. "chat" (LLM calls) or "tool".</summary>
    public IReadOnlyList<SpanRecord> Slowest(string? namePrefix, int top)
    {
        return AllSpans()
            .Where(s => string.IsNullOrEmpty(namePrefix) || s.Name.StartsWith(namePrefix, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(s => s.DurationMs)
            .Take(Math.Clamp(top, 1, 200))
            .ToList();
    }

    public IReadOnlyList<SpanRecord> Errors(int top)
    {
        return AllSpans()
            .Where(s => s.Status == nameof(ActivityStatusCode.Error))
            .OrderByDescending(s => s.Start)
            .Take(Math.Clamp(top, 1, 200))
            .ToList();
    }

    public IReadOnlyList<MetricRecord> Metrics()
    {
        return _metrics;
    }

    /// <summary>The trace as an indented waterfall, e.g. "  ├─ chat llama3.2:3b  1840 ms  [ok]".</summary>
    public static string RenderTree(IReadOnlyList<SpanRecord> spans)
    {
        var byParent = spans.GroupBy(s => s.ParentSpanId ?? "").ToDictionary(g => g.Key, g => g.OrderBy(s => s.Start).ToList());
        var ids = spans.Select(s => s.SpanId).ToHashSet();
        var roots = spans.Where(s => s.ParentSpanId == null || !ids.Contains(s.ParentSpanId)).OrderBy(s => s.Start).ToList();
        var start = spans.Count == 0 ? DateTimeOffset.MinValue : spans.Min(s => s.Start);
        var text = new System.Text.StringBuilder();

        void Write(SpanRecord span, string indent, bool last)
        {
            var offset = (span.Start - start).TotalMilliseconds;
            var status = span.Status == nameof(ActivityStatusCode.Error) ? "  ERROR" : "";
            var interesting = span.Attributes
                .Where(a => a.Key is Telemetry.Tags.GenAiInputTokens or Telemetry.Tags.GenAiOutputTokens
                    or Telemetry.Tags.ToolOutcome or Telemetry.Tags.AgentOutcome or Telemetry.Tags.ApprovalStatus
                    or "http.response.status_code" or "service.name")
                .Select(a => $"{a.Key}={a.Value}");

            text.Append(indent).Append(last ? "└─ " : "├─ ")
                .Append(span.Name)
                .Append($"  {span.DurationMs:F0} ms (at +{offset:F0} ms)")
                .Append(status);

            var extra = string.Join(", ", interesting);

            if (extra.Length > 0)
            {
                text.Append("  [").Append(extra).Append(']');
            }

            text.AppendLine();

            if (byParent.TryGetValue(span.SpanId, out var children))
            {
                for (var i = 0; i < children.Count; i++)
                {
                    Write(children[i], indent + (last ? "   " : "│  "), i == children.Count - 1);
                }
            }
        }

        for (var i = 0; i < roots.Count; i++)
        {
            Write(roots[i], "", i == roots.Count - 1);
        }

        return text.ToString();
    }

    private IEnumerable<SpanRecord> AllSpans()
    {
        var all = new List<SpanRecord>();

        foreach (var bucket in _traces.Values)
        {
            lock (bucket)
            {
                all.AddRange(bucket.Spans);
            }
        }

        return all;
    }

    private TraceBucket Bucket(string traceId)
    {
        var bucket = _traces.GetOrAdd(traceId, id =>
        {
            _order.Enqueue(id);
            return new TraceBucket();
        });

        // Forget the oldest traces so memory stays bounded.
        while (_order.Count > _maxTraces && _order.TryDequeue(out var oldest))
        {
            _traces.TryRemove(oldest, out _);
        }

        return bucket;
    }

    private static string? Format(object? value)
    {
        return value switch
        {
            null => null,
            string text => text,
            IEnumerable<object?> items => string.Join(",", items),
            _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)
        };
    }
}

/// <summary>Spans -> store.</summary>
public sealed class InMemorySpanExporter(InMemoryTelemetryStore store) : BaseExporter<Activity>
{
    public override ExportResult Export(in Batch<Activity> batch)
    {
        foreach (var activity in batch)
        {
            store.AddSpan(activity);
        }

        return ExportResult.Success;
    }
}

/// <summary>Logs -> store.</summary>
public sealed class InMemoryLogExporter(InMemoryTelemetryStore store) : BaseExporter<LogRecord>
{
    public override ExportResult Export(in Batch<LogRecord> batch)
    {
        foreach (var log in batch)
        {
            store.AddLog(log);
        }

        return ExportResult.Success;
    }
}

/// <summary>Metrics -> store (the latest cumulative values, replaced on every export).</summary>
public sealed class InMemoryMetricExporter(InMemoryTelemetryStore store) : BaseExporter<Metric>
{
    public override ExportResult Export(in Batch<Metric> batch)
    {
        var metrics = new List<MetricRecord>();

        foreach (var metric in batch)
        {
            var points = new List<MetricPointRecord>();

            foreach (ref readonly var point in metric.GetMetricPoints())
            {
                var tags = new List<string>();

                foreach (var tag in point.Tags)
                {
                    tags.Add($"{tag.Key}={tag.Value}");
                }

                var label = string.Join(", ", tags);

                switch (metric.MetricType)
                {
                    case MetricType.LongSum:
                    case MetricType.LongSumNonMonotonic:
                        points.Add(new MetricPointRecord(label, point.GetSumLong(), null, null, null, null));
                        break;
                    case MetricType.DoubleSum:
                    case MetricType.DoubleSumNonMonotonic:
                        points.Add(new MetricPointRecord(label, Math.Round(point.GetSumDouble(), 2), null, null, null, null));
                        break;
                    case MetricType.LongGauge:
                        points.Add(new MetricPointRecord(label, null, null, null, null, point.GetGaugeLastValueLong()));
                        break;
                    case MetricType.DoubleGauge:
                        points.Add(new MetricPointRecord(label, null, null, null, null, Math.Round(point.GetGaugeLastValueDouble(), 2)));
                        break;
                    case MetricType.Histogram:
                    case MetricType.ExponentialHistogram:
                        double? min = null;
                        double? max = null;

                        if (point.TryGetHistogramMinMaxValues(out var low, out var high))
                        {
                            min = Math.Round(low, 2);
                            max = Math.Round(high, 2);
                        }

                        points.Add(new MetricPointRecord(label, Math.Round(point.GetHistogramSum(), 2), point.GetHistogramCount(), min, max, null));
                        break;
                }
            }

            metrics.Add(new MetricRecord(metric.Name, metric.Unit, metric.Description, metric.MetricType.ToString(), points));
        }

        // One export call carries every metric of the reader, so replacing is correct.
        store.SetMetrics(metrics.OrderBy(m => m.Name).ToList());
        return ExportResult.Success;
    }
}
