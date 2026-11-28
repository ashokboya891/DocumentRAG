using DocumentRAG.Models;

namespace DocumentRAG.Services.SemanticKernel;

/// <summary>One function call made during a request (by the model or by our code).</summary>
public record ToolCallRecord(
    int Round,
    string Plugin,
    string Function,
    Dictionary<string, string?> Arguments,
    string ResultPreview,
    double ElapsedMs,
    string InvokedBy);

/// <summary>
/// Per-request (scoped) record of what Semantic Kernel did: every function call and
/// every source handed to the model. Sources get stable numbers across several
/// search calls, so the model's [n] citations map back to documents.
/// </summary>
public class AgentTrace
{
    private readonly object _lock = new();
    private readonly List<ToolCallRecord> _toolCalls = [];
    private readonly List<RetrievedChunk> _sources = [];

    public IReadOnlyList<ToolCallRecord> ToolCalls { get { lock (_lock) return _toolCalls.ToList(); } }

    public IReadOnlyList<RetrievedChunk> Sources { get { lock (_lock) return _sources.ToList(); } }

    public void RecordCall(ToolCallRecord call)
    {
        lock (_lock) _toolCalls.Add(call);
    }

    /// <summary>Returns the 1-based citation number, reusing it if the same text was already provided.</summary>
    public int AddSource(RetrievedChunk chunk)
    {
        lock (_lock)
        {
            var existing = _sources.FindIndex(s => s.FileName == chunk.FileName && s.Text == chunk.Text);

            if (existing >= 0)
                return existing + 1;

            _sources.Add(chunk);
            return _sources.Count;
        }
    }
}
