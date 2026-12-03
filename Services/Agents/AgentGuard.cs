using System.Globalization;
using System.Text.RegularExpressions;

namespace DocumentRAG.Services.Agents;

/// <summary>Checks done by plain code, because a small model cannot be trusted to check itself.</summary>
public static class AgentGuard
{
    // [1] or [1, 2]: a citation, not a fact.
    private static readonly Regex Citation = new Regex(@"\[\d+(\s*,\s*\d+)*\]");

    // "1. " at the start of a line: a list number, not a fact.
    private static readonly Regex ListNumber = new Regex(@"^\s*\d+[.)]\s", RegexOptions.Multiline);

    // 12   1,800   0.5
    private static readonly Regex Number = new Regex(@"\d+(,\d{2,3})*(\.\d+)?");

    // "According to fact [8], " at the start of a line.
    private static readonly Regex Opening = new Regex(
        @"^[ \t]*according to (the )?(provided )?(facts?|passages?|policy|sources?)\s*(\[\d+\])?,\s*",
        RegexOptions.IgnoreCase | RegexOptions.Multiline);

    // One citation such as [3], with the space before it.
    private static readonly Regex SingleCitation = new Regex(@"\s?\[(\d+)\]");

    // A lowercase letter at the start of a line.
    private static readonly Regex LineStart = new Regex("^[a-z]", RegexOptions.Multiline);

    /// <summary>
    /// Returns the numbers in the answer that appear nowhere in the evidence
    /// (tool results, question...). An empty list means the answer is fine.
    /// </summary>
    public static List<string> UnsupportedNumbers(string answer, params string[] evidence)
    {
        // 1. Remove citations and list numbers: they are not facts.
        var text = Citation.Replace(answer, " ");
        text = ListNumber.Replace(text, " ");

        // 2. Collect every number we are allowed to use.
        var known = new HashSet<decimal>();

        foreach (var piece in evidence)
        {
            foreach (var number in Numbers(piece))
            {
                known.Add(number);
            }
        }

        // 3. Known numbers that the answer itself shows (used for the product check below).
        var numbersInAnswer = Numbers(text);
        var shown = new HashSet<decimal>();

        foreach (var number in numbersInAnswer)
        {
            if (known.Contains(number) && number > 1)
            {
                shown.Add(number);
            }
        }

        // 4. Every number that is neither known nor a product we can verify is invented.
        var invented = new List<string>();
        var alreadyReported = new HashSet<decimal>();

        foreach (var number in numbersInAnswer)
        {
            if (known.Contains(number))
            {
                continue;
            }

            if (IsProductOfShownNumbers(number, shown))
            {
                continue;
            }

            if (alreadyReported.Add(number))
            {
                invented.Add(number.ToString(CultureInfo.InvariantCulture));
            }
        }

        return invented;
    }

    /// <summary>
    /// "150 km x INR 12 = 1800" is fine: 150 and 12 are known and shown in the answer,
    /// and code can check that 150 * 12 really is 1800.
    /// </summary>
    private static bool IsProductOfShownNumbers(decimal number, HashSet<decimal> shown)
    {
        foreach (var factor in shown)
        {
            if (number % factor == 0 && shown.Contains(number / factor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Removes citations of sources that do not exist, and "According to fact [8]," openings.</summary>
    public static string CleanAnswer(string answer, int sourceCount)
    {
        var text = Opening.Replace(answer, "");

        text = SingleCitation.Replace(text, match =>
        {
            var isNumber = int.TryParse(match.Groups[1].Value, out var citation);

            if (isNumber && citation >= 1 && citation <= sourceCount)
            {
                return match.Value; // a real source: keep it
            }

            return ""; // [8] with only 3 sources: remove it
        });

        text = text.Trim();

        // Removing "According to ..." can leave a line starting with a small letter.
        return LineStart.Replace(text, match => match.Value.ToUpperInvariant());
    }

    private static List<decimal> Numbers(string text)
    {
        var numbers = new List<decimal>();

        foreach (Match match in Number.Matches(text))
        {
            var digits = match.Value.Replace(",", "");

            if (decimal.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            {
                numbers.Add(number);
            }
        }

        return numbers;
    }
}
