namespace DocumentRAG.Models.Evaluation;

/// <summary>Result of checking the evaluation dataset against what is actually indexed.</summary>
public class DatasetValidationReport
{
    public bool IsValid => Issues.Count == 0;

    public int TestCases { get; set; }

    public int AnswerableCases { get; set; }

    public int UnanswerableCases { get; set; }

    public int EvidenceQuotes { get; set; }

    public int IndexedChunks { get; set; }

    public List<string> IndexedFiles { get; set; } = [];

    /// <summary>Files referenced by the dataset that are not in the index (upload them first).</summary>
    public List<string> MissingFiles { get; set; } = [];

    public List<string> Issues { get; set; } = [];
}
