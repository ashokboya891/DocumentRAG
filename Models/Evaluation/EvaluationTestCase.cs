namespace DocumentRAG.Models.Evaluation
{
    public class EvaluationTestCase
    {
        public int Id { get; set; }

        public string Question { get; set; } = string.Empty;

        public string ExpectedAnswer { get; set; } = string.Empty;

        public string ExpectedSourceFile { get; set; } = string.Empty;

        public List<int> ExpectedChunkIndexes { get; set; } = [];
    }
}
