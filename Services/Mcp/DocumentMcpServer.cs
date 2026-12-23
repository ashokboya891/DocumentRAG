using System.ComponentModel;
using System.Text;
using System.Text.Json;
using DocumentRAG.Services.Interfaces;
using DocumentRAG.Services.SemanticKernel;
using ModelContextProtocol.Server;

namespace DocumentRAG.Services.Mcp;

/// <summary>
/// MCP SERVER, part 1: TOOLS. Functions the host's model may call.
/// They reuse the same retrieval pipeline as /documents/search, so any MCP host
/// (Claude Code, Claude Desktop, VS Code...) gets exactly what the app's own users get.
///
/// Only READING tools are exposed. ReadOnly = true is sent to the host as an annotation,
/// so it can skip the "allow this tool?" question for them.
/// The [Description] texts are what the host's model reads to decide when to call a tool.
/// </summary>
[McpServerToolType]
public static class DocumentMcpTools
{
    [McpServerTool(Name = "search_documents", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "Searches the company's uploaded policy documents (HR, leave, attendance, remote work, IT security, " +
        "travel and expenses) with hybrid search + reranking, and returns the most relevant passages, " +
        "numbered like [1] with their file name. Use it for any question about company rules, amounts or procedures, " +
        "and cite the numbers in the answer.")]
    public static Task<string> SearchDocuments(
        DocumentSearchPlugin search,
        [Description("A focused search query in policy-document language, e.g. 'mileage reimbursement rate for personal car'.")]
        string query,
        CancellationToken cancellationToken)
    {
        // DocumentSearchPlugin is resolved from the HTTP request's DI scope, the same class
        // Semantic Kernel uses: one implementation, three front doors (SK, agents, MCP).
        return search.SearchDocumentsAsync(query, cancellationToken);
    }

    [McpServerTool(Name = "list_documents", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Lists the uploaded documents (file name and number of chunks). Use it when asked which documents or policies are available.")]
    public static async Task<string> ListDocuments(IQdrantService qdrant, CancellationToken cancellationToken)
    {
        var documents = await qdrant.ListDocumentsAsync(cancellationToken);

        if (documents.Count == 0)
        {
            return "No documents have been uploaded.";
        }

        var text = new StringBuilder();

        foreach (var document in documents.OrderBy(d => d.FileName, StringComparer.OrdinalIgnoreCase))
        {
            text.Append("- ").Append(document.FileName).Append(" (").Append(document.Chunks).AppendLine(" chunks)");
        }

        return text.ToString();
    }
}

/// <summary>
/// MCP SERVER, part 2: RESOURCES. Read-only data the HOST (or the user) chooses to load
/// as context, addressed by a URI. Unlike tools, the model does not call them by itself.
/// </summary>
[McpServerResourceType]
public static class DocumentMcpResources
{
    [McpServerResource(UriTemplate = "docs://documents", Name = "documents", MimeType = "application/json")]
    [Description("Every uploaded document with its id and number of chunks.")]
    public static async Task<string> Documents(IQdrantService qdrant, CancellationToken cancellationToken)
    {
        var documents = await qdrant.ListDocumentsAsync(cancellationToken);
        return JsonSerializer.Serialize(documents);
    }

    [McpServerResource(UriTemplate = "docs://documents/{fileName}", Name = "document", MimeType = "text/plain")]
    [Description("The full text of one uploaded document, rebuilt from its stored chunks.")]
    public static async Task<string> Document(
        IQdrantService qdrant,
        [Description("The document's file name, as list_documents shows it.")] string fileName,
        CancellationToken cancellationToken)
    {
        fileName = Uri.UnescapeDataString(fileName);

        var chunks = (await qdrant.GetAllChunksAsync(cancellationToken))
            .Where(c => string.Equals(c.FileName, fileName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (chunks.Count == 0)
        {
            throw new InvalidOperationException($"No document named '{fileName}'.");
        }

        return RebuildText(chunks);
    }

    /// <summary>
    /// Parents do not overlap, so their texts in order are the document. Without parents,
    /// the child chunks in order are the best we have (they overlap a little).
    /// </summary>
    internal static string RebuildText(List<Models.RetrievedChunk> chunks)
    {
        if (chunks.All(c => c.ParentText.Length > 0))
        {
            return string.Join("\n\n", chunks
                .GroupBy(c => c.ParentChunkIndex)
                .OrderBy(g => g.Key)
                .Select(g => g.First().ParentText.Trim()));
        }

        return string.Join("\n\n", chunks.OrderBy(c => c.ChunkIndex).Select(c => c.Text.Trim()));
    }
}

/// <summary>
/// MCP SERVER, part 3: PROMPTS. Ready-made prompt templates the USER picks in the host
/// (in Claude Code they appear as slash commands: /mcp__documentrag__policy_question).
/// </summary>
[McpServerPromptType]
public static class DocumentMcpPrompts
{
    [McpServerPrompt(Name = "policy_question")]
    [Description("Answer a question about company policy from the uploaded documents, with citations.")]
    public static string PolicyQuestion([Description("The policy question.")] string question)
    {
        return $"""
            Answer this question about company policy: {question}

            1. Call the search_documents tool (more than once with different wording if the first search misses).
            2. Answer ONLY from the passages it returns and cite them like [1].
            3. If the passages do not answer it, say the documents do not cover it. Do not guess amounts or rules.
            """;
    }

    [McpServerPrompt(Name = "summarize_document")]
    [Description("Summarize one uploaded policy document for a new employee.")]
    public static string SummarizeDocument([Description("The file name, as list_documents shows it.")] string fileName)
    {
        return $"""
            Read the resource docs://documents/{Uri.EscapeDataString(fileName)} (or search it with search_documents)
            and summarize it for a new employee: the 5-8 rules that matter most, with every amount and deadline exactly as written.
            """;
    }
}
