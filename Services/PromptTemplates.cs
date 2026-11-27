using System.Text;
using DocumentRAG.Models;

namespace DocumentRAG.Services;

/// <summary>
/// Prompts shared by every LLM provider, so Ollama and Claude are compared
/// on identical instructions.
/// </summary>
public static class PromptTemplates
{
    public const string NotFoundAnswer =
        "I could not find this information in the uploaded documents.";

    public const string AnswerSystemPrompt = $"""
        You are a document question-answering assistant. You answer strictly
        from the numbered sources supplied by the user and nothing else.

        Rules:
        1. Answer the question directly in the first sentence.
        2. Every factual statement must be supported by a source. Cite the
           source number in square brackets after the statement, e.g. [1] or [1][3].
        3. Do not add facts, numbers, names or recommendations that are not in the sources,
           even if you believe they are true.
        4. If the sources only partially answer the question, answer the supported part
           and say clearly which part is not covered.
        5. If the sources do not contain the answer at all, reply exactly:
           "{NotFoundAnswer}"
        6. Keep the answer concise: at most 5 sentences or a short bullet list.
        """;

    public static string BuildContext(IReadOnlyList<RetrievedChunk> context)
    {
        var builder = new StringBuilder();

        for (var i = 0; i < context.Count; i++)
        {
            builder.Append('[').Append(i + 1).Append("] (")
                .Append(context[i].FileName).AppendLine(")");
            builder.AppendLine(context[i].Text.Trim());
            builder.AppendLine();
        }

        return builder.ToString();
    }

    public static string BuildAnswerUserPrompt(
        string question,
        IReadOnlyList<RetrievedChunk> context) => $"""
        Sources:
        {BuildContext(context)}
        Question: {question}

        Answer (with [n] citations):
        """;
}
