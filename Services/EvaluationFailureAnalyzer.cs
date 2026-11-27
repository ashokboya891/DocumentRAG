using DocumentRAG.Models.Evaluation;

namespace DocumentRAG.Services;

public class EvaluationFailureAnalyzer
{
    /// <param name="result">The evaluated case.</param>
    /// <param name="expectedRelevantCount">Number of labelled relevant chunks for the case.</param>
    /// <param name="k">Final top-K.</param>
    public FailureAnalysisResult Analyze(EvaluationResult result, int expectedRelevantCount, int k)
    {
        var analysis = new FailureAnalysisResult();

        if (!result.Answerable)
            return AnalyzeUnanswerable(result, analysis);

        // Precision is only a problem when it is below what is achievable: with one
        // relevant chunk and K=3, a perfect retriever scores P@3 = 0.33, not 1.0.
        var achievablePrecision = k > 0 && expectedRelevantCount > 0
            ? Math.Min(expectedRelevantCount, k) / (double)Math.Max(1, result.RetrievedChunkIndexes.Count)
            : 0;

        if (result.RecallAtK < 1.0)
        {
            if (result.CandidateRecall < 1.0)
            {
                analysis.Findings.Add(new FailureFinding
                {
                    Category = "Candidate Retrieval",
                    Severity = "Warning",
                    Description = $"Relevant chunks were missing from the candidate pool (candidate recall {result.CandidateRecall:P0}). No reranker can recover them.",
                    Recommendation = "Increase CandidateK, enable query rewriting / keyword search, or review chunking and the embedding model."
                });
            }
            else
            {
                analysis.Findings.Add(new FailureFinding
                {
                    Category = "Reranking",
                    Severity = "Warning",
                    Description = $"Relevant chunks were in the candidate pool but the {result.AppliedRerankingMode} reranker did not keep them in the top {k}.",
                    Recommendation = "Try a different reranking mode or increase TopK."
                });
            }
        }

        // Metrics are rounded to 4 decimals, so compare with a matching tolerance.
        if (result.PrecisionAtK + 1e-3 < Math.Min(1.0, achievablePrecision))
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Retrieval Precision",
                Severity = "Warning",
                Description = $"Precision@{k} {result.PrecisionAtK:P0} is below the achievable {Math.Min(1.0, achievablePrecision):P0}.",
                Recommendation = "Irrelevant chunks outrank relevant ones; consider a stronger reranker or MinRerankScore."
            });
        }

        if (result.RerankFellBack)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Reranker Availability",
                Severity = "Warning",
                Description = $"{result.RerankingMode} reranking failed and fell back to fused order: {result.RerankError}",
                Recommendation = "Check that the Cross-Encoder service / LLM provider is running."
            });
        }

        if (result.Answer != null)
            AnalyzeAnswer(result.Answer, analysis);

        return Finish(analysis);
    }

    /// <summary>
    /// The documents do not cover the question: retrieval metrics are meaningless, and the
    /// only correct answer is "not found". Anything else is a hallucination risk.
    /// </summary>
    private static FailureAnalysisResult AnalyzeUnanswerable(EvaluationResult result, FailureAnalysisResult analysis)
    {
        var answer = result.Answer;

        if (answer != null && AnswerHeuristics.IsGenerationFailure(answer.GeneratedAnswer))
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Answer Generation",
                Severity = "Failure",
                Description = answer.GeneratedAnswer,
                Recommendation = "Check the LLM provider (Ollama logs / memory, or Claude API status)."
            });
        }
        else if (answer != null && !answer.IsAbstention)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Unanswerable Question",
                Severity = "Failure",
                Description = $"The documents do not cover this question, but the system answered: {answer.GeneratedAnswer}",
                Recommendation = "Raise AnswerableVectorScore or MinRerankScore, or strengthen the 'not found' rule in the answer prompt."
            });
        }

        return Finish(analysis);
    }

    private static FailureAnalysisResult Finish(FailureAnalysisResult analysis)
    {
        analysis.HasFailure = analysis.Findings.Any(x => x.Severity == "Failure");
        analysis.HasWarning = analysis.Findings.Any(x => x.Severity == "Warning");
        analysis.Status = analysis.HasFailure ? "Failed" : analysis.HasWarning ? "Warning" : "Passed";

        return analysis;
    }

    private static void AnalyzeAnswer(AnswerEvaluation answer, FailureAnalysisResult analysis)
    {
        if (AnswerHeuristics.IsGenerationFailure(answer.GeneratedAnswer))
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Answer Generation",
                Severity = "Failure",
                Description = answer.GeneratedAnswer,
                Recommendation = "Check the LLM provider (Ollama logs / memory, or Claude API status)."
            });

            return;
        }

        if (answer.IsFaithful == false)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Faithfulness",
                Severity = "Failure",
                Description = answer.UnsupportedClaims.Count > 0
                    ? $"Unsupported claims: {string.Join(" | ", answer.UnsupportedClaims)}"
                    : "The generated answer contains unsupported or contradictory information.",
                Recommendation = "Tighten the answer prompt or improve the retrieved context."
            });
        }
        else if (answer.IsFaithful == null)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Faithfulness Evaluation",
                Severity = "Warning",
                Description = "Faithfulness could not be evaluated.",
                Recommendation = "Review the judge response; consider a stronger JudgeProvider (e.g. Claude)."
            });
        }

        if (answer.IsAnswerRelevant == false)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Answer Relevance",
                Severity = "Failure",
                Description = answer.IsAbstention
                    ? "The system answered 'not found' although the question is answerable."
                    : "The generated answer does not properly address the question.",
                Recommendation = answer.IsAbstention
                    ? "The relevant chunk was likely not in the context; check retrieval for this case."
                    : "Review the question and answer generation prompt."
            });
        }
        else if (answer.IsAnswerRelevant == null)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Answer Relevance Evaluation",
                Severity = "Warning",
                Description = "Answer relevance could not be evaluated.",
                Recommendation = "Review the judge response."
            });
        }

        if (answer.IsAnswerCorrect == false)
        {
            analysis.Findings.Add(new FailureFinding
            {
                Category = "Answer Correctness",
                Severity = "Warning",
                Description = "The answer does not match the expected answer.",
                Recommendation = "Compare the generated answer with the reference; check retrieval and context."
            });
        }
    }
}
