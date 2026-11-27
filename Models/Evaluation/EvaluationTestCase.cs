namespace DocumentRAG.Models.Evaluation
{
    public class EvaluationTestCase
    {
        public int Id { get; set; }

        public string Question { get; set; } = string.Empty;

        public string ExpectedAnswer { get; set; } = string.Empty;

        /// <summary>
        /// False for questions the documents cannot answer: the correct behaviour is to
        /// abstain ("I could not find this information..."). Retrieval metrics are not
        /// computed for these cases.
        /// </summary>
        public bool Answerable { get; set; } = true;

        /// <summary>
        /// Preferred labels: short exact quotes from the source documents. A retrieved chunk
        /// is relevant when it contains the quote, so labels survive re-chunking.
        /// </summary>
        public List<ExpectedEvidence> ExpectedEvidence { get; set; } = [];

        /// <summary>Legacy labels by (sourceFile, chunkIndex); used only when ExpectedEvidence is empty.</summary>
        public List<ExpectedRelevantChunk> ExpectedRelevantChunks { get; set; } = [];

        /// <summary>Number of labelled relevant items (evidence quotes, or legacy chunks).</summary>
        public int ExpectedRelevantCount =>
            ExpectedEvidence.Count > 0 ? ExpectedEvidence.Count : ExpectedRelevantChunks.Count;
    }

    public class ExpectedEvidence
    {
        public string SourceFile { get; set; } = string.Empty;

        /// <summary>A short verbatim quote (compared case-, punctuation- and whitespace-insensitively).</summary>
        public string Text { get; set; } = string.Empty;
    }
}
