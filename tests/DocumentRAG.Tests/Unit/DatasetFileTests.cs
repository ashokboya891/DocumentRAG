using System.Text.Json;
using DocumentRAG.Models.Evaluation;
using DocumentRAG.Services;

namespace DocumentRAG.Tests.Unit;

/// <summary>Static checks on Evaluation/rag-test-dataset.json (no services needed).</summary>
public class DatasetFileTests
{
    private static readonly List<EvaluationTestCase> Cases = Load();

    private static List<EvaluationTestCase> Load()
    {
        var path = Path.Combine(TestPaths.ProjectRoot, "Evaluation", "rag-test-dataset.json");

        return JsonSerializer.Deserialize<List<EvaluationTestCase>>(
            File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    [Fact]
    public void HasEnoughCasesToCompareStrategies() => Assert.InRange(Cases.Count, 30, 200);

    [Fact]
    public void IdsAreUnique() =>
        Assert.Empty(Cases.GroupBy(c => c.Id).Where(g => g.Count() > 1).Select(g => g.Key));

    [Fact]
    public void AnswerableCasesHaveLabels_AndUnanswerableCasesDoNot()
    {
        Assert.All(Cases.Where(c => c.Answerable), c => Assert.True(c.ExpectedRelevantCount > 0, $"Case {c.Id} has no labels."));
        Assert.All(Cases.Where(c => !c.Answerable), c => Assert.Equal(0, c.ExpectedRelevantCount));
    }

    [Fact]
    public void IncludesUnanswerableCases() => Assert.Contains(Cases, c => !c.Answerable);

    [Fact]
    public void CoversAtLeastThreeDocuments() =>
        Assert.True(Cases.SelectMany(c => c.ExpectedEvidence).Select(e => e.SourceFile).Distinct().Count() >= 3);

    [Fact]
    public void EvidenceQuotesAreShort()
    {
        // Quotes must fit inside the 40-word child overlap, so they are never split across chunks.
        Assert.All(
            Cases.SelectMany(c => c.ExpectedEvidence.Select(e => (c.Id, e.Text))),
            e => Assert.True(TextTokenizer.Tokenize(e.Text).Count is > 1 and <= 25, $"Case {e.Id}: quote length."));
    }

    [Fact]
    public void BundledDocumentsContainTheirEvidence()
    {
        // The documents shipped in Evaluation/documents/source can be checked offline.
        var sources = Directory.GetFiles(Path.Combine(TestPaths.ProjectRoot, "Evaluation", "documents", "source"), "*.txt")
            .ToDictionary(f => Path.GetFileNameWithoutExtension(f) + ".pdf", File.ReadAllText, StringComparer.OrdinalIgnoreCase);

        var checkable = Cases
            .SelectMany(c => c.ExpectedEvidence.Select(e => (c.Id, e)))
            .Where(x => sources.ContainsKey(x.e.SourceFile))
            .ToList();

        Assert.NotEmpty(checkable);
        Assert.All(checkable, x =>
            Assert.True(EvidenceMatcher.Contains(sources[x.e.SourceFile], x.e.Text), $"Case {x.Id}: \"{x.e.Text}\" not in {x.e.SourceFile}."));
    }
}
