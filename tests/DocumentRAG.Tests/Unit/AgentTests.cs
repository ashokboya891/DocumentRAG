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

    /// <summary>A pretend Cross-Encoder: returns the score we choose, or fails like a stopped service.</summary>
    private sealed class FakeCrossEncoder : ICrossEncoderService
    {
        public float Score { get; set; } = 1f;

        public bool IsDown { get; set; }

        public Task<List<RetrievedChunk>> RerankAsync(string question, List<RetrievedChunk> chunks, int topK, CancellationToken ct = default)
        {
            if (IsDown)
            {
                throw new HttpRequestException("Cross-Encoder is not running.");
            }

            var result = new List<RetrievedChunk>();

            foreach (var chunk in chunks)
            {
                var scored = chunk.Clone();
                scored.RerankScore = Score;
                result.Add(scored);
            }

            return Task.FromResult(result);
        }

        public Task<bool> IsHealthyAsync(CancellationToken ct = default)
        {
            return Task.FromResult(!IsDown);
        }
    }

    private sealed class Setup
    {
        public FakeCrossEncoder CrossEncoder { get; } = new FakeCrossEncoder();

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
            Grader = new PassageGrader(Llm, Run, CrossEncoder, Options);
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

        // Cross-Encoder down = the proof is NOT verified, so there is nothing safe to quote.
        s.CrossEncoder.IsDown = true;

        var result = await new AgenticRagAgent(s.Llm, s.Tools, s.Writer, s.Grader, s.Run, s.Options).RunAsync("Mileage?", Ct);

        Assert.Equal(PromptTemplates.NotFoundAnswer, result.Answer);
    }

    [Fact]
    public async Task AgenticRag_QuotesVerifiedProofWhenWrittenAnswerIsBlocked()
    {
        // The 2FA run: the grader found the right sentence (score 1.00),
        // but the writer added a made-up section name and the check blocked it.
        var s = new Setup(_ => Mileage, 10,
            """{"type":"company"}""",
            """{"evidence":"Mileage is reimbursed at INR 12 per kilometre.","relevant":true}""",
            "According to the policy section on review, mileage is reimbursed weekly [1].",
            """{"supported":false}""");

        var result = await new AgenticRagAgent(s.Llm, s.Tools, s.Writer, s.Grader, s.Run, s.Options).RunAsync("Mileage rate?", Ct);

        Assert.Equal("Mileage is reimbursed at INR 12 per kilometre. [1]", result.Answer);
        Assert.Contains(result.Steps, x => x.Kind == "quote fallback");
    }

    [Theory]
    [InlineData("Mileage is reimbursed at INR 12 per kilometre", "Mileage is reimbursed at INR 12 per kilometre. [1]")]
    [InlineData("MFA is mandatory for the VPN.", "MFA is mandatory for the VPN. [2]")]
    [InlineData("This sentence is in no passage at all.", "This sentence is in no passage at all.")]
    public void QuoteAnswer_CitesThePassageTheProofCameFrom(string proof, string expected)
    {
        var passages = "[1] (Travel.pdf)\r\nMileage is reimbursed at INR 12 per kilometre.\r\n\r\n[2] (Security.pdf)\r\nMFA is mandatory for the VPN.\r\n";

        Assert.Equal(expected, AgenticRagAgent.QuoteAnswer(proof, passages));
    }

    // A REAL sentence that does not answer the question (the bug seen with "Is 2FA required?").
    private const string Mixed = "[1] (Travel.pdf)\nExpense claims must be submitted within 30 days of the trip.";

    [Fact]
    public async Task Grader_RejectsRealProofThatIsNotAboutTheQuestion()
    {
        var s = new Setup(_ => Mixed, 10,
            """{"evidence":"Expense claims must be submitted within 30 days of the trip.","relevant":true}""");
        s.CrossEncoder.Score = 0.0f; // measured: this pair really scores 0.00

        var relevant = await s.Grader.IsRelevantAsync("Is 2FA required?", "Is 2FA required?", Mixed, Ct);

        Assert.False(relevant);
        Assert.Contains(s.Run.Steps, x => x.Detail.Contains("not about the question"));
    }

    [Fact]
    public async Task Grader_AcceptsProofThatIsAboutTheQuestion()
    {
        var s = new Setup(_ => Mileage, 10,
            """{"evidence":"Mileage is reimbursed at INR 12 per kilometre.","relevant":true}""");
        s.CrossEncoder.Score = 0.9f;

        var relevant = await s.Grader.IsRelevantAsync("Mileage rate?", "Mileage rate?", Mileage, Ct);

        Assert.True(relevant);
    }

    [Fact]
    public async Task Grader_AcceptsRightProofInDifferentWords()
    {
        // 7.9 workflow run: "What is the mileage rate if I drive my own car for work?" vs
        // "personal car ... INR 12 per kilometre" really scores 0.25. The old pass mark (0.3) rejected it.
        var s = new Setup(_ => Mileage, 10,
            """{"evidence":"Mileage is reimbursed at INR 12 per kilometre.","relevant":true}""");
        s.CrossEncoder.Score = 0.25f;

        var relevant = await s.Grader.IsRelevantAsync(
            "What is the mileage rate if I drive my own car for work?",
            "What is the mileage rate if I drive my own car for work?",
            Mileage,
            Ct);

        Assert.True(relevant);
    }

    [Fact]
    public async Task Grader_UsesLlmVerdictWhenCrossEncoderIsDown()
    {
        var s = new Setup(_ => Mileage, 10,
            """{"evidence":"Mileage is reimbursed at INR 12 per kilometre.","relevant":true}""");
        s.CrossEncoder.IsDown = true;

        var relevant = await s.Grader.IsRelevantAsync("Mileage rate?", "Mileage rate?", Mileage, Ct);

        Assert.True(relevant);
        Assert.Contains(s.Run.Steps, x => x.Detail.Contains("Cross-Encoder unavailable"));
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

    /// <summary>A pretend LLM for Agent Framework: gives back the replies we wrote, in order.</summary>
    private sealed class ScriptedChatClient : IChatClient
    {
        private readonly Queue<ChatMessage> _replies;

        public ScriptedChatClient(params ChatMessage[] replies)
        {
            _replies = new Queue<ChatMessage>(replies);
        }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ChatResponse(_replies.Dequeue()));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            return null;
        }

        public void Dispose()
        {
        }
    }

    /// <summary>The LLM asks the calculator for 150 * 0.62 (0.62 is invented), then answers "$93".</summary>
    private static ChatMessage[] InventsARate(string callId)
    {
        var arguments = new Dictionary<string, object?>();
        arguments["expression"] = "150*0.62";

        var callCalculator = new ChatMessage(ChatRole.Assistant, [new FunctionCallContent(callId, "calculate", arguments)]);
        var answer = new ChatMessage(ChatRole.Assistant, "The cost for 150 km is $93.");

        return [callCalculator, answer];
    }

    /// <summary>One request to /agents/framework: a fresh diary and budget, the shared session store.</summary>
    private static Task<AgentResult> AskFrameworkAsync(AgentSessionStore sessions, string question, ChatMessage[] replies)
    {
        var setup = new Setup(_ => DocumentSearchPlugin.NothingFound, 10);
        var chat = new AgentChatClient(new ScriptedChatClient(replies), setup.Run);
        var service = new AgentFrameworkService(chat, setup.Tools, setup.Run, sessions);

        return service.AskAsync(question, "other", Ct);
    }

    [Fact]
    public async Task Framework_BlockedNumberStaysBlockedOnTheNextTurn()
    {
        // The bug from 7.9: turn 1 blocked the invented 0.62, but the saved session held our own
        // error message ("Error: 0.62 is in neither..."), so turn 2 treated 0.62 as known and said "$93".
        var sessions = new AgentSessionStore();
        const string question = "How much is that for 150 km?";

        var first = await AskFrameworkAsync(sessions, question, InventsARate("call-1"));
        var second = await AskFrameworkAsync(sessions, question, InventsARate("call-2"));

        Assert.Equal(PromptTemplates.NotFoundAnswer, first.Answer);
        Assert.Equal(PromptTemplates.NotFoundAnswer, second.Answer);
        Assert.Contains(second.Steps, s => s.Kind == "tool" && s.Result!.StartsWith("Error: 0.62"));
    }

    [Theory]
    [InlineData("Remember that I work in the Sales team.", "memory")]
    [InlineData("I am travelling to London next week", "memory")]
    [InlineData("Submit a leave request for 3 days next week", "tools")]
    [InlineData("Prepare me for an international business trip", "autonomous")]
    [InlineData("Make me a checklist for my first week", "autonomous")]
    [InlineData("What is the minimum password length, and how early must I request an international trip?", "team")]
    [InlineData("Is 2FA required? What is the hotel limit?", "team")]
    [InlineData("What is 17 * 23?", "simple")]
    [InlineData("How much is the mileage reimbursement for 150 km?", "framework")]
    [InlineData("Is 2FA required?", "rag")]
    [InlineData("What is the mileage rate if I drive my own car for work?", "rag")]
    [InlineData("How do I request annual leave?", "rag")]
    [InlineData("How many images are in my Downloads folder?", "files")]
    [InlineData("Where is my resume.pdf?", "files")]
    [InlineData("Move the videos from Downloads to Videos", "files")]
    [InlineData("Delete all videos in my Downloads folder", "files")]
    [InlineData("Can I post photos of the office on social media?", "rag")]
    [InlineData("How many days of annual leave do I get?", "rag")]
    public void Router_PicksTheRightAgent(string question, string expected)
    {
        var decision = ChatRouter.Decide(question);

        Assert.Equal(expected, decision.Agent);

        // The UI shows every rule, and the chosen one is the first that matched.
        Assert.Equal(8, decision.Checks.Count);
        Assert.Equal(expected, decision.Checks.First(c => c.Matched).Agent);
    }

    [Theory]
    [InlineData("How much is that for 150 km?", true)]
    [InlineData("What about international trips?", true)]
    [InlineData("And for interns?", true)]
    [InlineData("What is the hotel limit in London?", false)]
    public void Router_SpotsFollowUps(string message, bool expected) =>
        Assert.Equal(expected, ChatRouter.LooksLikeFollowUp(message));

    [Fact]
    public void Framework_NextTurnTrustsOnlyCheckedFacts()
    {
        var known = AgentFrameworkService.NextKnown(
            "",
            "What is the mileage rate?",
            "Mileage is reimbursed at INR 12 per kilometre.",
            "Mileage is INR 12 per kilometre.");

        Assert.Contains("INR 12", known);

        // A blocked answer ("not found") adds nothing; the question is kept.
        var next = AgentFrameworkService.NextKnown(known, "How much is that for 150 km?", "", PromptTemplates.NotFoundAnswer);

        Assert.Contains("150 km", next);
        Assert.DoesNotContain(PromptTemplates.NotFoundAnswer, next);
    }

    // ---------------- 7.10 File assistant: real files, in a temporary folder ----------------

    /// <summary>A throwaway folder with a few files, used as the only allowed root ("Downloads").</summary>
    private sealed class TempFolders : IDisposable
    {
        public TempFolders()
        {
            Root = Path.Combine(Path.GetTempPath(), "file-agent-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(Root, "Downloads", "Old"));
            Directory.CreateDirectory(Path.Combine(Root, "Pictures"));

            File.WriteAllText(Path.Combine(Root, "Downloads", "beach.jpg"), "x");
            File.WriteAllText(Path.Combine(Root, "Downloads", "party.png"), "x");
            File.WriteAllText(Path.Combine(Root, "Downloads", "resume.pdf"), "x");
            File.WriteAllText(Path.Combine(Root, "Downloads", "Old", "trip.jpg"), "x");
            File.WriteAllText(Path.Combine(Root, "Pictures", "beach.jpg"), "already here");

            var options = new FileAgentOptions();
            options.Roots["Downloads"] = Path.Combine(Root, "Downloads");
            options.Roots["Pictures"] = Path.Combine(Root, "Pictures");

            Approvals = new ApprovalStore();
            Moves = new FileMoveStore();
            Tools = new FileTools(Microsoft.Extensions.Options.Options.Create(options), Approvals, Moves);
        }

        public string Root { get; }
        public ApprovalStore Approvals { get; }
        public FileMoveStore Moves { get; }
        public FileTools Tools { get; }

        public void Dispose() => Directory.Delete(Root, true);
    }

    [Fact]
    public void Files_CountsByKind()
    {
        using var t = new TempFolders();

        Assert.Contains(": 3 images files", t.Tools.CountFiles("Downloads", "images"));
        Assert.Contains(": 2 images files", t.Tools.CountFiles("Downloads", "images", includeSubfolders: false));
        Assert.Contains(": 4 files", t.Tools.CountFiles("Downloads"));
    }

    [Fact]
    public void Files_SaysClearlyWhenTheSafetyLimitStoppedTheCount()
    {
        using var t = new TempFolders();
        var options = new FileAgentOptions { MaxScan = 2 };
        options.Roots["Downloads"] = Path.Combine(t.Root, "Downloads");
        var tools = new FileTools(Microsoft.Extensions.Options.Options.Create(options), t.Approvals, t.Moves);

        // 4 files but a limit of 2: the limit must never look like the real number.
        Assert.Contains("too many files to count", tools.CountFiles("Downloads"));
        Assert.Contains("MORE than 2 files", tools.FolderSummary("Downloads"));
        Assert.Contains("4 files", t.Tools.FolderSummary("Downloads"));
    }

    [Theory]
    [InlineData("photos", "images")]
    [InlineData("Pictures", "images")]
    [InlineData("movies", "videos")]
    [InlineData("pdfs", "documents")]
    [InlineData("", "all")]
    [InlineData("images", "images")]
    public void Files_UnderstandsEverydayWordsForKinds(string said, string expected) =>
        Assert.Equal(expected, FileTools.NormalizeKind(said));

    [Fact]
    public void Files_CountsPhotosLikeImages()
    {
        using var t = new TempFolders();

        Assert.Contains(": 3 images files", t.Tools.CountFiles("Downloads", "photos"));
    }

    [Fact]
    public void Files_FindGivesTheExactPath()
    {
        using var t = new TempFolders();

        Assert.Contains(Path.Combine(t.Root, "Downloads", "resume.pdf"), t.Tools.FindFiles("resume"));
        Assert.StartsWith("No file", t.Tools.FindFiles("does-not-exist"));
    }

    [Theory]
    [InlineData(@"C:\Windows")]
    [InlineData(@"Downloads\..\..")]
    [InlineData("Music")]
    public void Files_RefusesFoldersOutsideTheAllowedOnes(string folder)
    {
        using var t = new TempFolders();

        Assert.StartsWith("Error:", t.Tools.CountFiles(folder));
        Assert.StartsWith("Error:", t.Tools.ProposeMove("all", folder, "Pictures"));
    }

    [Fact]
    public void Files_MoveHappensOnlyAfterApproval_AndNeverOverwrites()
    {
        using var t = new TempFolders();
        var downloads = Path.Combine(t.Root, "Downloads");
        var pictures = Path.Combine(t.Root, "Pictures");

        var reply = t.Tools.ProposeMove("images", "Downloads", "Pictures");

        // 1. Only a plan: nothing has moved, and a person has something to approve.
        Assert.Contains("NOTHING has moved", reply);
        Assert.True(File.Exists(Path.Combine(downloads, "beach.jpg")));
        var pending = Assert.Single(t.Approvals.Pending);

        // 2. A person approves → the files move (subfolders are left alone).
        t.Approvals.Decide(pending.Id, true);
        var outcome = t.Moves.Execute(pending.Id);

        Assert.Equal("Moved 2 of 2 files.", outcome);
        Assert.False(File.Exists(Path.Combine(downloads, "beach.jpg")));
        Assert.True(File.Exists(Path.Combine(downloads, "Old", "trip.jpg")));
        Assert.True(File.Exists(Path.Combine(pictures, "party.png")));

        // 3. The existing Pictures\beach.jpg was kept; the new one got another name.
        Assert.Equal("already here", File.ReadAllText(Path.Combine(pictures, "beach.jpg")));
        Assert.True(File.Exists(Path.Combine(pictures, "beach (1).jpg")));

        // 4. A plan can only run once.
        Assert.Null(t.Moves.Execute(pending.Id));
    }

    [Fact]
    public void Supervisor_KeepsEveryTask_WhenTheModelWritesTasksTwice()
    {
        // A real llama3.2:3b reply: the key "tasks" twice. A normal reader keeps only the last one.
        var json = """
            {"tasks": [{"agent": "travel", "question": "hotel limit per night"}],
             "tasks": [{"agent": "travel", "question": "how many days before departure must I request a travel advance"}]}
            """;

        var tasks = MultiAgentTeam.ReadTasks(json);

        Assert.Equal(2, tasks.Count);
        Assert.Equal("hotel limit per night", tasks[0].Question);
        Assert.Contains("travel advance", tasks[1].Question);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"tasks": "oops"}""")]
    [InlineData("""{"tasks": [{"agent": "travel"}]}""")]
    public void Supervisor_BrokenPlan_GivesNoTasks(string? json)
    {
        Assert.Empty(MultiAgentTeam.ReadTasks(json));
    }
}
