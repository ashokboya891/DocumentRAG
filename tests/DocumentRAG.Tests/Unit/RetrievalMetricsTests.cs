using DocumentRAG.Models;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Services;

namespace DocumentRAG.Tests.Unit;

public class RetrievalMetricsTests
{
    private const string File = "policy.pdf";

    private static RetrievedChunk Chunk(int index, string text, string file = File) =>
        new() { FileName = file, ChunkIndex = index, Text = text };

    private static EvaluationTestCase Case(params string[] quotes) => new()
    {
        ExpectedEvidence = quotes.Select(q => new ExpectedEvidence { SourceFile = File, Text = q }).ToList()
    };

    private readonly RetrievalEvaluationService _service = new();

    [Fact]
    public void Evidence_FoundAtRank1_GivesFullRecallAndMrr()
    {
        var retrieved = new List<RetrievedChunk>
        {
            Chunk(0, "Passwords must be at least 14 characters long."),
            Chunk(1, "Screens lock after 5 minutes."),
            Chunk(2, "Use the VPN.")
        };

        var m = _service.Calculate(retrieved, Case("passwords must be at least 14 characters"), 3);

        Assert.Equal(1.0, m.RecallAtK);
        Assert.Equal(1.0, m.MrrAtK);
        Assert.Equal(1.0, m.HitRateAtK);
        Assert.Equal(0.3333, m.PrecisionAtK);
    }

    [Fact]
    public void Evidence_MatchIgnoresCasePunctuationAndWhitespace()
    {
        var retrieved = new List<RetrievedChunk> { Chunk(0, "The standard working day is 9:30 AM\nto 6:30 PM, Monday-Friday.") };

        var m = _service.Calculate(retrieved, Case("standard working day is 9:30 am to 6:30 pm, monday friday"), 3);

        Assert.Equal(1.0, m.RecallAtK);
    }

    [Fact]
    public void Evidence_RequiresWholeWords()
    {
        // "AI" must not match inside "available".
        var retrieved = new List<RetrievedChunk> { Chunk(0, "Approved tools are available to staff.") };

        var m = _service.Calculate(retrieved, Case("AI"), 3);

        Assert.Equal(0.0, m.RecallAtK);
    }

    [Fact]
    public void Evidence_RecallCountsEachQuoteOnce()
    {
        // Two quotes; only one retrieved, and it appears in two overlapping chunks.
        var retrieved = new List<RetrievedChunk>
        {
            Chunk(0, "connect through the company VPN when outside the office"),
            Chunk(1, "overlap: connect through the company VPN"),
            Chunk(2, "unrelated")
        };

        var m = _service.Calculate(retrieved, Case("company VPN", "approved devices"), 3);

        Assert.Equal(0.5, m.RecallAtK);
        Assert.Equal(0.6667, m.PrecisionAtK);
        Assert.True(m.NdcgAtK <= 1.0);
    }

    [Fact]
    public void Evidence_OnlyMatchesTheLabelledFile()
    {
        var retrieved = new List<RetrievedChunk> { Chunk(0, "notify your manager", file: "other.pdf") };

        var m = _service.Calculate(retrieved, Case("notify your manager"), 3);

        Assert.Equal(0.0, m.RecallAtK);
    }

    [Fact]
    public void Evidence_RelevantChunkAtRank2_GivesHalfMrr()
    {
        var retrieved = new List<RetrievedChunk>
        {
            Chunk(0, "unrelated"),
            Chunk(1, "Alcohol is never reimbursed.")
        };

        var m = _service.Calculate(retrieved, Case("alcohol is never reimbursed"), 3);

        Assert.Equal(0.5, m.MrrAtK);
    }

    [Fact]
    public void DuplicateChunks_AreCountedOnce()
    {
        var chunk = Chunk(0, "Alcohol is never reimbursed.");
        var retrieved = new List<RetrievedChunk> { chunk, chunk, Chunk(1, "unrelated") };

        var m = _service.Calculate(retrieved, Case("alcohol is never reimbursed"), 3);

        Assert.Equal(0.5, m.PrecisionAtK); // 1 relevant of 2 distinct chunks
    }

    [Fact]
    public void LegacyChunkLabels_StillWork()
    {
        var testCase = new EvaluationTestCase
        {
            ExpectedRelevantChunks = [new ExpectedRelevantChunk { SourceFile = File, ChunkIndex = 2 }]
        };

        var retrieved = new List<RetrievedChunk> { Chunk(1, "a"), Chunk(2, "b") };

        var m = _service.Calculate(retrieved, testCase, 3);

        Assert.Equal(1.0, m.RecallAtK);
        Assert.Equal(0.5, m.MrrAtK);
    }
}
