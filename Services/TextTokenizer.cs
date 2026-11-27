using System.Text.RegularExpressions;

namespace DocumentRAG.Services;

/// <summary>
/// Lightweight tokenizer shared by keyword search (BM25) so query terms and
/// document terms are normalized identically.
/// </summary>
public static partial class TextTokenizer
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "about", "after", "all", "also", "am", "an", "and", "any", "are", "as", "at",
        "be", "been", "before", "being", "but", "by", "can", "could", "did", "do", "does",
        "doing", "for", "from", "had", "has", "have", "having", "he", "her", "here", "hers",
        "him", "his", "how", "i", "if", "in", "into", "is", "it", "its", "me", "more", "most",
        "my", "no", "nor", "not", "of", "on", "or", "our", "ours", "she", "should", "so",
        "some", "such", "than", "that", "the", "their", "them", "then", "there", "these",
        "they", "this", "those", "to", "too", "us", "was", "we", "were", "what", "when",
        "where", "which", "while", "who", "whom", "why", "will", "with", "would", "you",
        "your", "yours", "please", "tell", "explain"
    };

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex WordRegex();

    /// <summary>All lowercase word tokens (keeps duplicates, for term frequency).</summary>
    public static List<string> Tokenize(string text) =>
        WordRegex()
            .Matches(text.ToLowerInvariant())
            .Select(m => m.Value)
            .ToList();

    /// <summary>Distinct, meaningful query terms (stop words and 1-char tokens removed).</summary>
    public static List<string> QueryTerms(string text) =>
        Tokenize(text)
            .Where(t => t.Length > 1 && !StopWords.Contains(t))
            .Distinct()
            .ToList();
}
