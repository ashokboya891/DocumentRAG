using System.ComponentModel;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.SemanticKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace DocumentRAG.Tests.Unit;

/// <summary>Section 6.5 — Semantic Kernel wiring tested without any LLM.</summary>
public class SemanticKernelTests
{
    [Fact]
    public void DocumentSearchPlugin_ExposesDescribedFunctions()
    {
        // Metadata is built by reflection; the dependencies are never called here.
        var plugin = KernelPluginFactory.CreateFromObject(
            new DocumentSearchPlugin(null!, null!, new AgentTrace(), NullLogger<DocumentSearchPlugin>.Instance),
            DocumentSearchPlugin.PluginName);

        Assert.Equal(["list_documents", "search_documents"], plugin.Select(f => f.Name).Order());

        var search = plugin["search_documents"];
        Assert.Contains("policy documents", search.Description);

        // CancellationToken is injected by SK and must not be shown to the model.
        var parameter = Assert.Single(search.Metadata.Parameters);
        Assert.Equal("query", parameter.Name);
        Assert.True(parameter.IsRequired);
        Assert.False(string.IsNullOrWhiteSpace(parameter.Description));
    }

    [Fact]
    public void PromptFunctions_LoadFromDirectory_WithInputVariables()
    {
        var directory = Path.Combine(TestPaths.ProjectRoot, "Prompts", SemanticKernelRagService.PromptPluginName);

        var plugin = new Kernel().CreatePluginFromPromptDirectory(directory, SemanticKernelRagService.PromptPluginName);

        Assert.Equal(["AnswerWithCitations", "ClassifyQuestion"], plugin.Select(f => f.Name).Order());
        Assert.Equal(["context", "question"], plugin["AnswerWithCitations"].Metadata.Parameters.Select(p => p.Name).Order());
        Assert.Equal(["question"], plugin["ClassifyQuestion"].Metadata.Parameters.Select(p => p.Name));
    }

    [Fact]
    public async Task AnswerPrompt_RendersVariables()
    {
        var template = await File.ReadAllTextAsync(
            Path.Combine(TestPaths.ProjectRoot, "Prompts", "DocumentPrompts", "AnswerWithCitations", "skprompt.txt"),
            TestContext.Current.CancellationToken);

        var prompt = await new KernelPromptTemplateFactory()
            .Create(new PromptTemplateConfig(template))
            .RenderAsync(new Kernel(), new KernelArguments
            {
                ["question"] = "What is the mileage rate?",
                ["context"] = "[1] (travel.pdf) INR 12 per kilometre"
            }, TestContext.Current.CancellationToken);

        Assert.Contains("What is the mileage rate?", prompt);
        Assert.Contains("INR 12 per kilometre", prompt);
        Assert.Contains("<message role=\"system\">", prompt);
    }

    [Fact]
    public async Task ManualFunctionCalling_RunsRequestedTool_ThenReturnsFinalAnswer()
    {
        var trace = new AgentTrace();

        // Turn 1: the model asks for a tool call. Turn 2: it answers from the result.
        var chat = new ScriptedChat(
            Reply(new FunctionCallContent("search_documents", DocumentSearchPlugin.PluginName, "call-1",
                new KernelArguments { ["query"] = "mileage rate personal car" })),
            Reply(new TextContent("The mileage rate is INR 12 per kilometre [1].")));

        var service = CreateService(chat, trace);

        var answer = await service.AskAsync("What is the mileage rate?", autoInvoke: false, TestContext.Current.CancellationToken);

        Assert.Equal("The mileage rate is INR 12 per kilometre [1].", answer.Answer);
        Assert.Equal(2, answer.ModelRounds);

        var call = Assert.Single(answer.ToolCalls);
        Assert.Equal("search_documents", call.Function);
        Assert.Equal("mileage rate personal car", call.Arguments["query"]);
        Assert.Equal("Code (manual)", call.InvokedBy);
        Assert.Contains("INR 12", call.ResultPreview);

        // The tool result was sent back to the model before its second turn.
        Assert.Contains(chat.SecondTurnHistory!, m => m.Items.OfType<FunctionResultContent>().Any());
    }

    [Fact]
    public async Task ManualFunctionCalling_NoToolCall_AnswersDirectly()
    {
        var chat = new ScriptedChat(Reply(new TextContent("Paris is the capital of France.")));

        var answer = await CreateService(chat, new AgentTrace())
            .AskAsync("What is the capital of France?", autoInvoke: false, TestContext.Current.CancellationToken);

        Assert.Equal("Paris is the capital of France.", answer.Answer);
        Assert.Empty(answer.ToolCalls);
    }

    private static SemanticKernelRagService CreateService(ScriptedChat chat, AgentTrace trace)
    {
        var builder = Kernel.CreateBuilder();
        builder.Services.AddSingleton<IChatCompletionService>(chat);
        builder.Plugins.AddFromObject(new FakeDocuments(trace), DocumentSearchPlugin.PluginName);

        return new SemanticKernelRagService(
            builder.Build(),
            trace,
            Options.Create(new SemanticKernelOptions()),
            NullLogger<SemanticKernelRagService>.Instance);
    }

    private static ChatMessageContent Reply(KernelContent item) =>
        new(AuthorRole.Assistant, [item]);

    /// <summary>Stands in for DocumentSearchPlugin (same function name and signature).</summary>
    private sealed class FakeDocuments(AgentTrace trace)
    {
        [KernelFunction("search_documents"), Description("Searches documents.")]
        public string Search([Description("query")] string query)
        {
            var n = trace.AddSource(new Models.RetrievedChunk { FileName = "travel.pdf", Text = "INR 12 per kilometre" });
            return $"[{n}] (travel.pdf) Employees are reimbursed at INR 12 per kilometre.";
        }
    }

    /// <summary>A chat model that replays scripted replies (no LLM).</summary>
    private sealed class ScriptedChat(params ChatMessageContent[] replies) : IChatCompletionService
    {
        private int _turn;

        public ChatHistory? SecondTurnHistory { get; private set; }

        public IReadOnlyDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?> { ["ModelId"] = "scripted" };

        public Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
            ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default)
        {
            if (_turn == 1)
                SecondTurnHistory = new ChatHistory(chatHistory);

            return Task.FromResult<IReadOnlyList<ChatMessageContent>>([replies[Math.Min(_turn++, replies.Length - 1)]]);
        }

        public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
            ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
