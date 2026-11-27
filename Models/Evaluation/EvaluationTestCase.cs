namespace DocumentRAG.Models.Evaluation
{
    public class EvaluationTestCase
    {
        public int Id { get; set; }

        public string Question { get; set; } = string.Empty;

        public string ExpectedAnswer { get; set; } = string.Empty;

        public List<ExpectedRelevantChunk> ExpectedRelevantChunks { get; set; } = [];

    }
}
