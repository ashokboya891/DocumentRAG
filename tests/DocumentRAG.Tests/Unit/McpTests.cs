using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Interfaces;
using DocumentRAG.Services.Mcp;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace DocumentRAG.Tests.Unit;

/// <summary>Stage 8 MCP: the allow-list rule, tool names, result text, and a real client/server round trip in memory.</summary>
public class McpTests
{
    // ---------------- Client side: which external tools the agent may use ----------------

    [Theory]
    [InlineData(new string[0], "read_text_file", true, true)]       // read-only, no list: allowed
    [InlineData(new string[0], "write_file", false, false)]         // marked as writing: blocked
    [InlineData(new string[0], "move_file", null, false)]           // not marked at all: blocked
    [InlineData(new[] { "write_file" }, "write_file", false, true)] // chosen on purpose: allowed
    [InlineData(new[] { "write_file" }, "read_text_file", true, false)] // a list means ONLY the list
    [InlineData(new[] { "Write_File" }, "write_file", false, true)] // names ignore case
    public void Decide_FollowsTheAllowList(string[] allowed, string tool, bool? readOnly, bool expected)
    {
        var (isAllowed, reason) = McpClientHub.Decide(allowed, tool, readOnly);

        Assert.Equal(expected, isAllowed);
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Theory]
    [InlineData("filesystem", "read_text_file", "filesystem__read_text_file")]
    [InlineData("my server", "get.thing", "my_server__get_thing")]
    public void ToolName_IsPrefixedAndSafe(string server, string tool, string expected)
    {
        Assert.Equal(expected, McpAgent.ToolName(server, tool));
    }

    [Fact]
    public void ToolName_IsCutAt64Characters()
    {
        Assert.Equal(64, McpAgent.ToolName("server", new string('x', 100)).Length);
    }

    [Fact]
    public void ToText_JoinsTextBlocks_MarksErrors_AndCuts()
    {
        var ok = new CallToolResult { Content = [new TextContentBlock { Text = "a" }, new TextContentBlock { Text = "b" }] };
        Assert.Equal("a" + Environment.NewLine + "b", McpTracedFunction.ToText(ok, 1000));

        var failed = new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = "no such file" }] };
        Assert.StartsWith("Error: no such file", McpTracedFunction.ToText(failed, 1000));

        var big = new CallToolResult { Content = [new TextContentBlock { Text = new string('z', 5000) }] };
        Assert.Contains("[... cut at 600 characters]", McpTracedFunction.ToText(big, 600));
    }

    // ---------------- Server side ----------------

    [Fact]
    public void RebuildText_UsesParentsInOrder_WithoutDuplicates()
    {
        var chunks = new List<RetrievedChunk>
        {
            new() { ChunkIndex = 2, ParentChunkIndex = 1, ParentText = "second", Text = "c" },
            new() { ChunkIndex = 0, ParentChunkIndex = 0, ParentText = "first", Text = "a" },
            new() { ChunkIndex = 1, ParentChunkIndex = 0, ParentText = "first", Text = "b" }
        };

        Assert.Equal("first\n\nsecond", DocumentMcpResources.RebuildText(chunks));
    }

    [Fact]
    public async Task Server_RoundTrip_OverStreamableHttp()
    {
        // A tiny web host in memory with only the MCP server and a fake vector store.
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IQdrantService>(new FakeQdrant());
        builder.Services
            .AddMcpServer(o => o.ServerInfo = new Implementation { Name = "documentrag", Version = "test" })
            .WithHttpTransport(o => o.Stateless = true)
            .WithTools([typeof(DocumentMcpTools)])
            .WithResources([typeof(DocumentMcpResources)])
            .WithPrompts([typeof(DocumentMcpPrompts)]);

        await using var app = builder.Build();
        app.MapMcp("/mcp");
        await app.StartAsync(TestContext.Current.CancellationToken);

        var ct = TestContext.Current.CancellationToken;
        var http = app.GetTestServer().CreateClient();

        await using var client = await McpClient.CreateAsync(
            new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "mcp") }, http, null, false),
            cancellationToken: ct);

        // tools/list: names, and the read-only annotation the client-side allow-list relies on.
        var tools = await client.ListToolsAsync(cancellationToken: ct);
        Assert.Equal(["list_documents", "search_documents"], tools.Select(t => t.Name).Order());
        Assert.All(tools, t => Assert.True(t.ProtocolTool.Annotations?.ReadOnlyHint));

        // tools/call
        var result = await client.CallToolAsync("list_documents", cancellationToken: ct);
        var text = McpTracedFunction.ToText(result, 1000);
        Assert.Contains("Leave_Policy.pdf (4 chunks)", text);

        // prompts/list + resources
        var prompts = await client.ListPromptsAsync(cancellationToken: ct);
        Assert.Contains(prompts, p => p.Name == "policy_question");

        var templates = await client.ListResourceTemplatesAsync(cancellationToken: ct);
        Assert.Contains(templates, t => t.UriTemplate == "docs://documents/{fileName}");
    }

    private sealed class FakeQdrant : IQdrantService
    {
        public Task<List<StoredDocument>> ListDocumentsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new List<StoredDocument> { new(Guid.NewGuid(), "Leave_Policy.pdf", 4) });

        public Task<List<RetrievedChunk>> GetAllChunksAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new List<RetrievedChunk>());

        public Task<bool> DocumentExistsAsync(string documentHash) => throw new NotSupportedException();
        public Task StoreChunksAsync(Guid documentId, string documentHash, string fileName, List<DocumentChunk> chunks, float[][] embeddings) => throw new NotSupportedException();
        public Task<List<RetrievedChunk>> SearchSimilarChunksAsync(float[] queryEmbedding, int topK = 3, Guid? documentId = null, float? minimumSimilarityScore = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteDocumentChunksAsync(Guid documentId) => throw new NotSupportedException();
        public Task<Guid?> GetDocumentIdByFileNameAsync(string fileName) => throw new NotSupportedException();
        public Task<int> DeleteAllChunksAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<List<RetrievedChunk>> SearchKeywordChunksAsync(string question, int topK = 3, Guid? documentId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
