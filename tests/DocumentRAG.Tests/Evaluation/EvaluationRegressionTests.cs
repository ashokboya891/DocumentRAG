using System.Text;
using System.Text.Json;

namespace DocumentRAG.Tests.Evaluation;

/// <summary>
/// Quality regression tests against the live stack. They fail when a change (code,
/// prompt, model, chunking, thresholds) makes retrieval or answers worse than the
/// recorded baseline in evaluation-thresholds.json.
///
///   dotnet test --filter "Category!=Evaluation"   unit tests only (no services)
///   dotnet test --filter "Category=Evaluation"    retrieval + routing regression (~2-4 min)
///   RAG_EVAL_FULL=1 dotnet test ...               also answer quality with LLM judges (slow)
/// </summary>
[Trait("Category", "Evaluation")]
public class EvaluationRegressionTests(EvaluationFixture fixture) : IClassFixture<EvaluationFixture>
{
    private void SkipIfUnavailable()
    {
        if (fixture.SkipReason != null)
            Assert.Skip(fixture.SkipReason);
    }

    [Fact]
    public async Task DatasetLabels_ResolveAgainstTheIndex()
    {
        SkipIfUnavailable();

        var response = await fixture.Client.GetStringAsync("/evaluation/dataset/validate", TestContext.Current.CancellationToken);
        var report = JsonDocument.Parse(response).RootElement;

        var issues = report.GetProperty("issues").EnumerateArray().Select(i => i.GetString()).ToList();

        Assert.True(issues.Count == 0, "Dataset labels are stale:\n" + string.Join("\n", issues));
    }

    [Fact]
    public async Task Retrieval_DoesNotRegress()
    {
        SkipIfUnavailable();

        var expected = fixture.Thresholds.GetProperty("retrieval");
        var modes = expected.EnumerateObject().Select(m => m.Name).ToList();

        var report = await fixture.PostAsync("/evaluation/compare", new { rerankingModes = modes, retrievalOnly = true });

        var failures = new StringBuilder();

        foreach (var summary in report.GetProperty("summaries").EnumerateArray())
        {
            var mode = summary.GetProperty("rerankingMode").GetString()!;
            var limits = expected.GetProperty(mode);

            Check(failures, mode, "Recall@K", summary.GetProperty("averageRecallAtK").GetDouble(), limits.GetProperty("minRecallAtK").GetDouble());
            Check(failures, mode, "MRR", summary.GetProperty("meanReciprocalRank").GetDouble(), limits.GetProperty("minMrr").GetDouble());
            Check(failures, mode, "Candidate recall", summary.GetProperty("averageCandidateRecall").GetDouble(), limits.GetProperty("minCandidateRecall").GetDouble());

            Assert.Equal(0, summary.GetProperty("rerankFallbackCount").GetInt32());
        }

        Assert.True(failures.Length == 0, "Retrieval regressed:\n" + failures + "\n" + WorstCases(report));
    }

    /// <summary>
    /// Guards the routing that broke silently when switching to llama3.2:3b: off-topic
    /// questions must get general answers, uncovered company questions "not found", and
    /// covered questions an answer from the documents.
    /// </summary>
    [Fact]
    public async Task QuestionRouting_DoesNotRegress()
    {
        SkipIfUnavailable();

        var failures = new List<string>();

        foreach (var routing in fixture.Thresholds.GetProperty("routing").EnumerateArray())
        {
            var question = routing.GetProperty("question").GetString()!;
            var expectedMode = routing.GetProperty("answerMode").GetString()!;

            var response = await fixture.PostAsync("/documents/search", new { question });
            var actualMode = response.GetProperty("answerMode").GetString();

            if (actualMode != expectedMode)
                failures.Add($"'{question}': expected {expectedMode}, got {actualMode}. Answer: {response.GetProperty("answer").GetString()}");
        }

        Assert.True(failures.Count == 0, "Question routing regressed:\n" + string.Join("\n", failures));
    }

    /// <summary>
    /// Section 6.4: with function calling, the MODEL must choose to call
    /// search_documents for a policy question and answer from its result.
    /// </summary>
    [Fact]
    public async Task SemanticKernel_FunctionCalling_SearchesAndCites()
    {
        SkipIfUnavailable();

        var response = await fixture.PostAsync("/sk/ask", new
        {
            question = "What is the mileage rate if I drive my own car for work?",
            invocation = "auto"
        });

        var calls = response.GetProperty("toolCalls").EnumerateArray().ToList();
        var answer = response.GetProperty("answer").GetString() ?? string.Empty;

        Assert.Contains(calls, c => c.GetProperty("function").GetString() == "search_documents");
        Assert.Contains("12", answer);
    }

    [Fact]
    public async Task SemanticKernel_StructuredOutput_ClassifiesQuestions()
    {
        SkipIfUnavailable();

        foreach (var (question, category) in new[]
                 {
                     ("Is 2FA required?", "CompanyPolicy"),
                     ("What is the capital of France?", "GeneralKnowledge")
                 })
        {
            var response = await fixture.PostAsync("/sk/classify", new { question });

            Assert.True(response.GetProperty("parsed").GetBoolean(), $"Unparseable: {response.GetProperty("raw").GetString()}");
            Assert.Equal(category, response.GetProperty("classification").GetProperty("category").GetString());
        }
    }

    [Fact]
    public async Task AnswerQuality_DoesNotRegress()
    {
        SkipIfUnavailable();

        if (Environment.GetEnvironmentVariable("RAG_EVAL_FULL") != "1")
            Assert.Skip("Set RAG_EVAL_FULL=1 to run answer generation + LLM judges over the whole dataset (slow).");

        var limits = fixture.Thresholds.GetProperty("answers");
        var mode = limits.GetProperty("rerankingMode").GetString()!;

        var report = await fixture.PostAsync("/evaluation/compare", new { rerankingModes = new[] { mode } });
        var summary = report.GetProperty("summaries")[0];

        var failures = new StringBuilder();

        Check(failures, mode, "Faithfulness %", Value(summary, "faithfulnessRate"), limits.GetProperty("minFaithfulnessRate").GetDouble());
        Check(failures, mode, "Correctness %", Value(summary, "answerCorrectnessRate"), limits.GetProperty("minAnswerCorrectnessRate").GetDouble());
        Check(failures, mode, "Correct abstention %", Value(summary, "correctAbstentionRate"), limits.GetProperty("minCorrectAbstentionRate").GetDouble());

        var maxAbstention = limits.GetProperty("maxAbstentionRate").GetDouble();
        var abstention = Value(summary, "abstentionRate");

        if (abstention > maxAbstention)
            failures.AppendLine($"{mode}: wrong 'not found' rate {abstention} > {maxAbstention}");

        Assert.True(failures.Length == 0, "Answer quality regressed:\n" + failures + "\n" + WorstCases(report));
    }

    private static double Value(JsonElement summary, string property) =>
        summary.GetProperty(property).ValueKind == JsonValueKind.Number ? summary.GetProperty(property).GetDouble() : 0;

    private static void Check(StringBuilder failures, string mode, string metric, double actual, double minimum)
    {
        if (actual + 1e-9 < minimum)
            failures.AppendLine($"{mode}: {metric} {actual:0.####} < {minimum:0.####}");
    }

    /// <summary>Failed cases with their findings, so a red test says why.</summary>
    private static string WorstCases(JsonElement report)
    {
        var lines = report.GetProperty("individualResults").EnumerateArray()
            .Where(r => r.GetProperty("failureAnalysis").GetProperty("status").GetString() != "Passed")
            .Take(15)
            .Select(r =>
            {
                var findings = string.Join("; ", r.GetProperty("failureAnalysis").GetProperty("findings").EnumerateArray()
                    .Select(f => $"{f.GetProperty("category").GetString()}: {f.GetProperty("description").GetString()}"));

                return $"  #{r.GetProperty("testCaseId").GetInt32()} [{r.GetProperty("rerankingMode").GetString()}] {r.GetProperty("question").GetString()} -> {findings}";
            });

        return "Cases needing attention:\n" + string.Join("\n", lines);
    }
}
