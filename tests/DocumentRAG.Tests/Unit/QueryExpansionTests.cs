using DocumentRAG.Models;
using DocumentRAG.Services;
using DocumentRAG.Services.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocumentRAG.Tests.Unit;

public class QueryExpansionTests
{
    [Theory]
    // Real failures seen with llama3.2:3b: the model copied a prompt example.
    [InlineData("What is a good way to learn Python?", "What are the procedures for submitting a leave request?", true)]
    [InlineData("What is the capital of France?", "What is the policy for working from home?", true)]
    [InlineData("How to apply leave?", "What is the procedure for requesting paid time off?", true)]
    // Good rewrites keep at least one key term.
    [InlineData("Who do I tell if the attendance system is down?", "Who should an employee notify when the attendance system is unavailable?", false)]
    [InlineData("How do I submit planned leave?", "What is the process for submitting a planned leave request?", false)]
    // One-term questions may be expanded freely.
    [InlineData("what about wfh?", "What is the policy for working from home?", false)]
    public void HasDrifted_DetectsTopicChanges(string question, string rewrite, bool drifted)
    {
        Assert.Equal(drifted, QueryRewritingService.HasDrifted(question, rewrite));
    }

    [Fact]
    public async Task MultiQuery_ParsesNumberedLines_AndDropsDriftAndDuplicates()
    {
        var llm = new FakeChat("""
            1. What is the minimum length required for a password?
            2) How many characters must a password contain?
            - What are the procedures for submitting a leave request?
            * How many characters must a password contain?
            """);

        var service = new QueryRewritingService(llm, NullLogger<QueryRewritingService>.Instance);

        var variants = await service.GenerateQueryVariantsAsync("What is the minimum password length?", 3);

        Assert.Equal(
            ["What is the minimum length required for a password?", "How many characters must a password contain?"],
            variants);
    }

    [Fact]
    public async Task MultiQuery_ReturnsEmpty_WhenTheLlmFails()
    {
        var service = new QueryRewritingService(new FakeChat(throws: true), NullLogger<QueryRewritingService>.Instance);

        Assert.Empty(await service.GenerateQueryVariantsAsync("What is the minimum password length?", 3));
    }

    [Fact]
    public async Task Rewrite_FallsBackToOriginal_OnDrift()
    {
        var llm = new FakeChat("What are the procedures for submitting a leave request?");
        var service = new QueryRewritingService(llm, NullLogger<QueryRewritingService>.Instance);

        Assert.Equal("What is a good way to learn Python?", await service.RewriteQueryAsync("What is a good way to learn Python?"));
    }

    private sealed class FakeChat(string response = "", bool throws = false) : IChatCompletionService
    {
        public string ProviderName => "Fake";

        public string ModelName => "fake";

        public Task<string> GenerateAnswerAsync(string question, List<RetrievedChunk> context, CancellationToken cancellationToken = default)
            => Task.FromResult(response);

        public Task<string> GenerateCompletionAsync(string prompt, CompletionOptions? options = null, CancellationToken cancellationToken = default)
            => throws ? throw new HttpRequestException("LLM down") : Task.FromResult(response);
    }
}
