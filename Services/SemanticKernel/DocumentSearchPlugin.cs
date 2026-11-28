using System.ComponentModel;
using System.Text;
using DocumentRAG.Services.Interfaces;
using Microsoft.SemanticKernel;

namespace DocumentRAG.Services.SemanticKernel;

/// <summary>
/// Section 6.2 — a Semantic Kernel plugin made of NATIVE functions (C# code the model
/// can call). It reuses the existing RAG pipeline (hybrid search, RRF, Cross-Encoder,
/// parent context), so Semantic Kernel adds orchestration, not a second retriever.
///
/// The [KernelFunction] name and the [Description] texts are what the LLM sees when it
/// decides whether and how to call a function — they are part of the prompt.
/// </summary>
public sealed class DocumentSearchPlugin
{
    public const string PluginName = "Documents";

    public const string NothingFound =
        "No relevant passages were found in the uploaded documents for this query.";

    private readonly RetrievalPipeline _pipeline;
    private readonly IQdrantService _qdrantService;
    private readonly AgentTrace _trace;
    private readonly ILogger<DocumentSearchPlugin> _logger;

    public DocumentSearchPlugin(
        RetrievalPipeline pipeline,
        IQdrantService qdrantService,
        AgentTrace trace,
        ILogger<DocumentSearchPlugin> logger)
    {
        _pipeline = pipeline;
        _qdrantService = qdrantService;
        _trace = trace;
        _logger = logger;
    }

    [KernelFunction("search_documents")]
    [Description(
        "Searches the company's uploaded policy documents (HR, leave, attendance, remote work, " +
        "IT security, travel and expenses) and returns the most relevant passages, each numbered " +
        "like [1]. Use it for any question about company rules, policies or procedures. " +
        "Cite the numbers in your answer.")]
    public async Task<string> SearchDocumentsAsync(
        [Description("A focused search query in policy-document language, e.g. 'mileage reimbursement rate for personal car'.")]
        string query,
        CancellationToken cancellationToken = default)
    {
        // The model already chose the query, so the pipeline's own LLM rewrite is
        // switched off: one less LLM call, and the agent stays in control of wording.
        var result = await _pipeline.RunAsync(
            query,
            new RetrievalSettings { EnableQueryRewriting = false, MultiQueryCount = 0 },
            cancellationToken);

        if (result.Context.Count == 0)
        {
            _logger.LogInformation("search_documents('{Query}'): no passages.", query);
            return NothingFound;
        }

        var text = new StringBuilder();

        // Below the answerability threshold the passages may be off-topic. Instead of
        // hiding them (the fixed pipeline's choice), tell the model and let it judge —
        // the answer prompt already requires "not found" when they do not answer.
        if (!result.Retrieval.IsAnswerable)
        {
            text.AppendLine("Note: these are low-confidence matches. Use them only if they actually answer the question.");
            text.AppendLine();
        }

        foreach (var chunk in result.Context)
        {
            var number = _trace.AddSource(chunk);
            text.Append('[').Append(number).Append("] (").Append(chunk.FileName).AppendLine(")");
            text.AppendLine(chunk.Text.Trim());
            text.AppendLine();
        }

        return text.ToString();
    }

    [KernelFunction("list_documents")]
    [Description("Lists the file names of all uploaded documents. Use it when the user asks which documents or policies are available.")]
    public async Task<string> ListDocumentsAsync(CancellationToken cancellationToken = default)
    {
        var chunks = await _qdrantService.GetAllChunksAsync(cancellationToken);

        var files = chunks
            .Select(c => c.FileName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order()
            .ToList();

        return files.Count == 0 ? "No documents have been uploaded." : string.Join("\n", files);
    }
}
