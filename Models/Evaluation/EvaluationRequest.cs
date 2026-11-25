namespace DocumentRAG.Models.Evaluation
{
    public class EvaluationRequest
    {
        public int TopK { get; set; } = 3;

        public List<int>? TestCaseIds { get; set; }

        public string RerankingMode { get; set; } = "LLM";
    }
}
