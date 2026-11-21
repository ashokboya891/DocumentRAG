using DocumentRAG.Models.Evaluation;

namespace DocumentRAG.Services;

public class EvaluationFailureAnalyzer
{
    public FailureAnalysisResult Analyze(EvaluationResult result)
    {
        var analysis = new FailureAnalysisResult();

        if (result.PrecisionAtK < 1.0)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Retrieval Precision",
                Description = "Some retrieved chunks are irrelevant.",
                Recommendation = "Review chunking, embeddings and retrieval parameters."
            });
        }

        if (result.RecallAtK < 1.0)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Retrieval Recall",
                Description = "Some relevant chunks were not retrieved.",
                Recommendation = "Review TopK, embeddings and retrieval strategy."
            });
        }

        if (!result.IsFaithful)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Faithfulness",
                Description = "The generated answer contains unsupported information.",
                Recommendation = "Review the LLM prompt and retrieved context."
            });
        }

        if (!result.IsAnswerRelevant)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Answer Relevance",
                Description = "The generated answer does not properly address the question.",
                Recommendation = "Review the question and answer generation prompt."
            });
        }

        analysis.HasFailure = analysis.Findings.Any();

        return analysis;
    }
}