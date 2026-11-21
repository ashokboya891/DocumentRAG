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
                Severity = "Warning",
                Description = "Some retrieved chunks may be irrelevant.",
                Recommendation = "Review chunking, embeddings and retrieval parameters."
            });
        }

        if (result.RecallAtK < 1.0)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Retrieval Recall",
                Severity = "Warning",
                Description = "Some relevant chunks were not retrieved.",
                Recommendation = "Review TopK, embeddings and retrieval strategy."
            });
        }

        if (result.IsFaithful == false)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Faithfulness",
                Severity = "Failure",
                Description = "The generated answer contains unsupported or contradictory information.",
                Recommendation = "Review the retrieved context and answer generation."
            });
        }
        else if (result.IsFaithful == null)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Faithfulness Evaluation",
                Severity = "Warning",
                Description = "Faithfulness could not be evaluated.",
                Recommendation = "Review the faithfulness evaluator response and Ollama JSON parsing."
            });
        }

        if (!result.IsAnswerRelevant)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Answer Relevance",
                Severity = "Failure",
                Description = "The generated answer does not properly address the question.",
                Recommendation = "Review the question and answer generation prompt."
            });
        }

        // Determine the overall status.
        analysis.HasFailure = analysis.Findings
            .Any(x => x.Severity == "Failure");

        analysis.HasWarning = analysis.Findings
            .Any(x => x.Severity == "Warning");

        analysis.Status = analysis.HasFailure
            ? "Failed"
            : analysis.HasWarning
                ? "Warning"
                : "Passed";

        return analysis;
    }
}