using DocumentRAG.Models;

namespace DocumentRAG.Services;

/// <summary>
/// Builds the generation context from reranked child chunks (small-to-big retrieval).
///
///  * Children are matched with precise ~200-word embeddings; generation gets the
///    surrounding ~800-word parent so answers are not cut mid-section.
///  * Parents are ordered by their BEST child's rank (not first-seen), and deduplicated.
///  * A word budget keeps the prompt bounded: when a parent would overflow the budget,
///    its matched child chunks are used instead, so a relevant hit is never dropped
///    just because its parent is long.
/// </summary>
public static class ContextBuilder
{
    public static List<RetrievedChunk> Build(
        IReadOnlyList<RetrievedChunk> rankedChildren,
        bool useParentContext,
        int maxContextWords)
    {
        if (rankedChildren.Count == 0)
            return [];

        if (!useParentContext)
            return TakeWithinBudget(rankedChildren.Select(c => c.Clone()), maxContextWords);

        var groups = rankedChildren
            .Select((chunk, rank) => (chunk, rank))
            .GroupBy(x => x.chunk.ParentId == Guid.Empty || string.IsNullOrWhiteSpace(x.chunk.ParentText)
                ? $"child:{x.chunk.Key}"
                : $"parent:{x.chunk.ParentId}")
            .OrderBy(g => g.Min(x => x.rank))
            .ToList();

        var context = new List<RetrievedChunk>();
        var usedWords = 0;

        foreach (var group in groups)
        {
            var children = group.OrderBy(x => x.rank).Select(x => x.chunk).ToList();
            var best = children[0];

            var hasParent = group.Key.StartsWith("parent:", StringComparison.Ordinal);
            var parentWords = hasParent ? WordCount(best.ParentText) : 0;

            RetrievedChunk entry;

            if (hasParent && (usedWords + parentWords <= maxContextWords || context.Count == 0))
            {
                // Keep ChunkIndex = best-matching child so sources stay traceable;
                // ParentChunkIndex identifies the expanded section.
                entry = best.Clone();
                entry.Text = best.ParentText;
            }
            else
            {
                // Fall back to the matched child text(s) of this parent, in document order.
                entry = best.Clone();
                entry.Text = string.Join(
                    "\n...\n",
                    children.OrderBy(c => c.ChunkIndex).Select(c => c.Text).Distinct());
            }

            entry.Score = children.Max(c => c.Score);
            entry.RerankScore = children.Max(c => c.RerankScore);

            var words = WordCount(entry.Text);

            if (context.Count > 0 && usedWords + words > maxContextWords)
                break;

            context.Add(entry);
            usedWords += words;
        }

        return context;
    }

    private static List<RetrievedChunk> TakeWithinBudget(IEnumerable<RetrievedChunk> chunks, int maxWords)
    {
        var result = new List<RetrievedChunk>();
        var used = 0;

        foreach (var chunk in chunks)
        {
            var words = WordCount(chunk.Text);

            if (result.Count > 0 && used + words > maxWords)
                break;

            result.Add(chunk);
            used += words;
        }

        return result;
    }

    private static int WordCount(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}
