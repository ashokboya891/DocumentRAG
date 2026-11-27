namespace DocumentRAG.Models
{
    public class SearchRequest
    {
        public string Question { get; set; } = string.Empty;

        public Guid? DocumentId { get; set; }

        /// <summary>Optional override: Baseline | LLM | CrossEncoder (default from configuration).</summary>
        public string? RerankingMode { get; set; }

        /// <summary>Optional override of the final number of chunks.</summary>
        public int? TopK { get; set; }

        /// <summary>Include candidate/rerank diagnostics in the response.</summary>
        public bool IncludeDiagnostics { get; set; }
    }
}
