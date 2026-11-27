using DocumentRAG.Services;

namespace DocumentRAG.Tests.Unit;

public class AnswerHeuristicsTests
{
    [Theory]
    [InlineData("I could not find this information in the uploaded documents.", true)]
    [InlineData("There is no mention of a company travel policy in the provided source document [1].", true)]
    [InlineData("Employees must notify their manager [1].", false)]
    [InlineData("", false)]
    public void IsAbstention(string answer, bool expected) =>
        Assert.Equal(expected, AnswerHeuristics.IsAbstention(answer));

    [Fact]
    public void LongAnswerEndingWithNotFound_IsNotAnAbstention()
    {
        // A real answer that also says one part is missing still makes claims to judge.
        var answer = "Employees working remotely must follow their team's agreed working hours and remain " +
                     "reachable through approved communication channels [8]. They should attend scheduled " +
                     "meetings [8]. I could not find this information in the uploaded documents.";

        Assert.False(AnswerHeuristics.IsAbstention(answer));
    }

    [Fact]
    public void GenerationFailure_IsDetected() =>
        Assert.True(AnswerHeuristics.IsGenerationFailure($"{AnswerHeuristics.GenerationFailedPrefix} Ollama 500]"));
}
