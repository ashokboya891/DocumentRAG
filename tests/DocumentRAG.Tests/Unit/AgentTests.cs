using System.Text.Json;
using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services;
using DocumentRAG.Services.Agents;
using DocumentRAG.Services.Interfaces;
using DocumentRAG.Services.SemanticKernel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Tests.Unit;

/// <summary>Stage 7 agents with a scripted LLM: no Ollama, no Qdrant, milliseconds.</summary>
public class AgentTests
{
    private const string Mileage = "[1] (Travel.pdf)\nMileage is reimbursed at INR 12 per kilometre.";

    private sealed class ScriptedLlm(params string[] replies) : IChatCompletionService
    {
        private readonly Queue<string> _replies = new(replies);

        public string ProviderName => "Fake";
        public string ModelName => "scripted";

        public Task<string> GenerateAnswerAsync(string question, List<RetrievedChunk> context, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<string> GenerateCompletionAsync(string prompt, CompletionOptions? options = null, CancellationToken ct = default) =>
            Task.FromResult(_replies.Dequeue());
    }

    private sealed class FakeTools(Func<string, string> search) : IAgentToolSource
    {
        public IReadOnlyList<AIFunction> Functions { get; } =
        [
            AIFunctionFactory.Create((string query) => search(query), AgentTools.Search),
            AIFunctionFactory.Create(AgentTools.Calculate, "calculate"),
            AIFunctionFactory.Create(AgentTools.GetDate, "get_date"),
            AIFunctionFactory.Create((string type, string details) => "submitted", AgentTools.SubmitRequest)
        ];
    }

    private sealed class Setup
    {
        public IOptions<AgentOptions> Options { get; }
        public AgentRun Run { get; }
        public AgentLlm Llm { get; }
        public AgentToolbox Tools { get; }
        public AgentWriter Writer { get; }
        public PassageGrader Grader { get; }

        public Setup(Func<string, string> search, int maxLlmCalls, params string[] replies)
        {
            Options = Microsoft.Extensions.Options.Options.Create(new AgentOptions { MaxLlmCalls = maxLlmCalls });
            var trace = new AgentTrace();
            trace.AddSource(new RetrievedChunk { FileName = "Travel.pdf", Text = Mileage });
            Run = new AgentRun(Options, trace);
            Llm = new AgentLlm(new ScriptedLlm(replies), Run);
            Tools = new AgentToolbox(new FakeTools(search), Run);
            Writer = new AgentWriter(Llm, Run);
            Grader = new PassageGrader(Llm, Run);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    [Theory]
    [InlineData("12 * 150", "1800")]
    [InlineData("2 + 3 * 4", "14")]
    [InlineData("(2 + 3) * -4", "-20")]
    [InlineData("1,000 / 8", "125")]
    public void Calculator_Works(string expression, string expected) =>
        Assert.Equal($"{expression} = {expected}", AgentTools.Calculate(expression));

    [Theory]
    [InlineData("System.Exit(1)")]
    [InlineData("2 +")]
    [InlineData("(2")]
    [InlineData("")]
    public void Calculator_RejectsEverythingElse(string expression) =>
        Assert.Throws<FormatException>(() => Calculator.Evaluate(expression));

    [Theory]
    [InlineData("It is INR 12 [1].", 0)]
    [InlineData("It is INR 15 [1].", 1)]
    [InlineData("1. It is INR 12 [1][7]", 0)]
    public void Guard_FindsInventedNumbers(string answer, int invented) =>
        Assert.Equal(invented, AgentGuard.UnsupportedNumbers(answer, Mileage).Count);

    [Theory]
    [InlineData("\"3*4\"")]
    [InlineData("{\"expression\":\"3*4\"}")]
    [InlineData("{\"input\":\"3*4\"}")]
    public void Toolbox_AcceptsSloppyArguments(string json)
    {
        var setup = new Setup(_ => Mileage, 5);
        Assert.Equal("3*4", setup.Tools.ReadArguments("calculate", Json(json))["expression"]);
    }

    [Theory]
    [InlineData("calculate(expression=12*150)", "calculate", "12*150")]
    [InlineData("search_documents(query='dress code')", "search_documents", "dress code")]
    [InlineData("search_documents(query=", "search_documents", "")]
    [InlineData("finish()", "finish", "")]
    public void Toolbox_ReadsBrokenToolNames(string raw, string name, string argument)
    {
        Assert.Equal(name, AgentToolbox.CleanName(raw));
        Assert.Equal(argument, AgentToolbox.InlineArgument(raw));
    }

    [Theory]
    [InlineData("Mileage is reimbursed at INR 12 per kilometre.", true)]
    [InlineData("Employees must wear formal clothes on weekdays.", false)]
    [InlineData("none", false)]
    public void Grader_OnlyAcceptsRealQuotes(string quote, bool expected) =>
        Assert.Equal(expected, PassageGrader.IsQuoteFrom(quote, Mileage));

    [Fact]
    public async Task Toolbox_TurnsMistakesIntoText()
    {
        var tools = new Setup(_ => throw new InvalidOperationException("Qdrant is down"), 5).Tools;

        Assert.StartsWith("Error: there is no tool", await tools.InvokeAsync("delete_all", new Dictionary<string, object?>(), Ct));
        Assert.Contains("needs: query", await tools.InvokeAsync(AgentTools.Search, new Dictionary<string, object?>(), Ct));
        Assert.StartsWith("Error:", await tools.SearchAsync("x", Ct));
    }

    [Fact]
    public async Task Toolbox_BlocksActionsUnlessAllowed()
    {
        var tools = new Setup(_ => Mileage, 5).Tools;
        var arguments = new Dictionary<string, object?> { ["type"] = "leave", ["details"] = "Friday" };

        Assert.StartsWith("Error: there is no tool", await tools.InvokeAsync(AgentTools.SubmitRequest, arguments, Ct));
        Assert.Equal("submitted", await tools.InvokeAsync(AgentTools.SubmitRequest, arguments, Ct, allowActions: true));
    }

    [Fact]
    public async Task ReAct_SearchesThenCalculatesThenAnswers()
    {
        var s = new Setup(_ => Mileage, 10,
            """{"thought":"find the rate","action":"search_documents","arguments":{"query":"mileage rate"}}""",
            """{"thought":"multiply","action":"calculate","arguments":{"expression":"12*150"}}""",
            """{"thought":"done","action":"finish","arguments":{}}""",
            "You get INR 1,800 [1].");

        var result = await new ReActAgent(s.Llm, s.Tools, s.Writer, s.Run, s.Options).RunAsync("I drove 150 km. How much?", Ct);

        Assert.Equal("You get INR 1,800 [1].", result.Answer);
        Assert.Equal(2, result.Steps.Count(x => x.Kind == "tool"));
        Assert.Equal(4, result.LlmCalls);
    }

    [Fact]
    public async Task ReAct_MustLookBeforeFinishing_AndInventedNumberIsBlocked()
    {
        var s = new Setup(_ => Mileage, 10,
            """{"thought":"I know it","action":"finish","arguments":{}}""",
            """{"thought":"done","action":"finish","arguments":{}}""",
            "The rate is INR 99 [1].");

        var result = await new ReActAgent(s.Llm, s.Tools, s.Writer, s.Run, s.Options).RunAsync("Mileage rate?", Ct);

        Assert.Contains(result.Steps, x => x.Kind == "tool");
        Assert.Equal(PromptTemplates.NotFoundAnswer, result.Answer);
    }

    [Fact]
    public async Task ReAct_StopsWhenItRepeatsItself()
    {
        const string same = """{"thought":"again","action":"search_documents","arguments":{"query":"dress code"}}""";
        var s = new Setup(_ => DocumentSearchPlugin.NothingFound, 10, same, same);

        var result = await new ReActAgent(s.Llm, s.Tools, s.Writer, s.Run, s.Options).RunAsync("Dress code?", Ct);

        Assert.Equal(PromptTemplates.NotFoundAnswer, result.Answer);
        Assert.Equal(2, result.LlmCalls); // the model was never asked to write an answer
    }

    [Fact]
    public async Task Planning_RefusesToCalculateWithInventedNumbers()
    {
        var s = new Setup(_ => Mileage, 10,
            """{"searches":["mileage rate"]}""",
            """{"needed":true,"expression":"99*150"}""",
            "The rate is INR 12 per kilometre [1].");

        var result = await new PlanningAgent(s.Llm, s.Tools, s.Writer, s.Run).RunAsync("I drove 150 km. How much?", Ct);

        Assert.Contains(result.Steps, x => x.Detail.StartsWith("calculate") && x.Result!.StartsWith("Error: 99"));
    }

    [Fact]
    public async Task AgenticRag_RewordsAndTriesAgain()
    {
        var s = new Setup(q => q.Contains("multi-factor") ? "[1] MFA is mandatory." : DocumentSearchPlugin.NothingFound, 10,
            """{"type":"company"}""",
            """{"query":"multi-factor authentication"}""",
            """{"evidence":"MFA is mandatory.","relevant":true}""",
            "MFA is mandatory [1].",
            """{"supported":true}""");

        var result = await new AgenticRagAgent(s.Llm, s.Tools, s.Writer, s.Grader, s.Run, s.Options).RunAsync("Is 2FA required?", Ct);

        Assert.Equal("MFA is mandatory [1].", result.Answer);
        Assert.Contains(result.Steps, x => x.Kind == "rewrite");
    }

    [Theory]
    [InlineData("""{"supported":false}""")]
    [InlineData("not json")]
    public async Task AgenticRag_BlocksUnsupportedAnswers(string verdict)
    {
        var s = new Setup(_ => Mileage, 10,
            """{"type":"company"}""", """{"evidence":"reimbursed at INR 12 per kilometre","relevant":true}""", "Mileage is paid weekly [1].", verdict);

        var result = await new AgenticRagAgent(s.Llm, s.Tools, s.Writer, s.Grader, s.Run, s.Options).RunAsync("Mileage?", Ct);

        Assert.Equal(PromptTemplates.NotFoundAnswer, result.Answer);
    }

    [Fact]
    public async Task Team_FallsBackToReportsWhenCriticRejects()
    {
        var s = new Setup(_ => Mileage, 10,
            """{"tasks":[{"agent":"travel","question":"rate?"},{"agent":"hr","question":"who pays?"}]}""",
            "Report A [1].", "Report B [1].", "Merged.", """{"problem":"missing","approved":false}""");

        var result = await new MultiAgentTeam(s.Llm, s.Tools, s.Writer, s.Run).RunAsync("rate and who pays?", Ct);

        Assert.Contains("Report A", result.Answer);
        Assert.Contains("Report B", result.Answer);
    }

    [Fact]
    public async Task Autonomous_KeepsItsFindingsWhenTheBudgetRunsOut()
    {
        var s = new Setup(_ => Mileage, 2,
            """{"tasks":["What is the mileage rate?","Which receipts are needed?"]}""", "INR 12 [1].");

        var result = await new AutonomousAgent(s.Llm, s.Tools, s.Writer, s.Run, s.Options).RunAsync("Prepare a trip", Ct);

        Assert.Contains("INR 12", result.Answer);
        Assert.Contains(result.Steps, x => x.Kind == "stop");
        Assert.Equal(2, result.LlmCalls);
    }

    [Fact]
    public void Approval_CanOnlyBeDecidedOnce()
    {
        var store = new ApprovalStore();
        var action = store.Propose("leave", "Friday");

        Assert.True(store.Decide(action.Id, true)!.Approved);
        Assert.Null(store.Decide(action.Id, true));
        Assert.Empty(store.Pending);
    }

    [Theory]
    [InlineData("Submit a leave request for Friday", true)]
    [InlineData("How do I submit a leave request?", false)]
    [InlineData("What is the mileage rate", false)]
    public void ToolCalling_ActsOnlyWhenAsked(string question, bool expected) =>
        Assert.Equal(expected, ToolCallingAgent.MayAct(question));

    [Theory]
    [InlineData("User's password is hunter2", true)]
    [InlineData("User works in Finance", false)]
    public void Memory_DoesNotKeepSecrets(string fact, bool secret) =>
        Assert.Equal(secret, AgentMemoryStore.LooksSecret(fact));

    [Theory]
    [InlineData("User works in Finance", true)]
    [InlineData("User works in Sales", false)]
    public void Memory_OnlyKeepsWhatTheUserSaid(string fact, bool expected) =>
        Assert.Equal(expected, MemoryAgent.IsFrom(fact, "I'm Ravi from Finance"));

    [Theory]
    [InlineData("My password is hunter2", true)]
    [InlineData("my bank PIN: 1234", true)]
    [InlineData("What is the minimum password length?", false)]
    [InlineData("Can I share my password with a colleague?", false)]
    public void Memory_RefusesSharedSecrets(string message, bool expected) =>
        Assert.Equal(expected, AgentMemoryStore.SharesSecret(message));

    [Theory]
    [InlineData("150 km x INR 12 = 1800", 0)]
    [InlineData("150 km x INR 12 = 1900", 1)]
    [InlineData("You get 1800", 1)]
    public void Guard_VerifiesProducts(string answer, int invented) =>
        Assert.Equal(invented, AgentGuard.UnsupportedNumbers(answer, Mileage, "I drove 150 km").Count);

    [Theory]
    [InlineData("According to fact [8], the rate is INR 12 [1].", "The rate is INR 12 [1].")]
    [InlineData("The rate is INR 12 [8].", "The rate is INR 12.")]
    public void Guard_RemovesCitationsThatDoNotExist(string answer, string expected) =>
        Assert.Equal(expected, AgentGuard.CleanAnswer(answer, sourceCount: 3));

    [Fact]
    public void Workflow_CancelAndQueueLimit()
    {
        var store = new WorkflowStore();
        var run = store.Start("goal")!;

        Assert.True(store.Cancel(run.Id));
        Assert.False(store.Cancel("nope"));

        for (var i = 0; i < 4; i++)
            Assert.NotNull(store.Start("goal"));

        Assert.Null(store.Start("one too many"));
    }
}
