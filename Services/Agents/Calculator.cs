using System.Globalization;

namespace DocumentRAG.Services.Agents;

/// <summary>
/// Calculates + - * / and parentheses, nothing else. The expression is written by an LLM,
/// so it is read character by character here and never handed to anything that could run code.
///
/// How it reads "2 + 3 * 4":
///   Sum     = Product (+ or - Product)...     2  +  (3 * 4)
///   Product = Factor  (* or / Factor)...      3  *  4
///   Factor  = number, -Factor or (Sum)
/// Because Sum calls Product, multiplication happens before addition.
/// </summary>
public static class Calculator
{
    private const int MaxLength = 200; // also limits how deep the parentheses can go

    public static decimal Evaluate(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression) || expression.Length > MaxLength)
        {
            throw new FormatException($"The expression must be 1 to {MaxLength} characters.");
        }

        var text = expression.Replace(" ", "").Replace(",", "");
        var position = 0;
        var value = Sum(text, ref position);

        // Something was left over, for example a letter.
        if (position != text.Length)
        {
            throw new FormatException("Use only numbers, + - * / and parentheses.");
        }

        return value;
    }

    private static decimal Sum(string text, ref int position)
    {
        var value = Product(text, ref position);

        while (position < text.Length && (text[position] == '+' || text[position] == '-'))
        {
            var sign = text[position];
            position++;

            var right = Product(text, ref position);

            if (sign == '+')
            {
                value = value + right;
            }
            else
            {
                value = value - right;
            }
        }

        return value;
    }

    private static decimal Product(string text, ref int position)
    {
        var value = Factor(text, ref position);

        while (position < text.Length && (text[position] == '*' || text[position] == '/'))
        {
            var sign = text[position];
            position++;

            var right = Factor(text, ref position);

            if (sign == '*')
            {
                value = value * right;
            }
            else
            {
                value = value / right;
            }
        }

        return value;
    }

    private static decimal Factor(string text, ref int position)
    {
        // A minus sign in front: -5
        if (position < text.Length && text[position] == '-')
        {
            position++;
            return -Factor(text, ref position);
        }

        // Parentheses: (2 + 3)
        if (position < text.Length && text[position] == '(')
        {
            position++;
            var inner = Sum(text, ref position);

            if (position >= text.Length || text[position] != ')')
            {
                throw new FormatException("Missing ')'.");
            }

            position++;
            return inner;
        }

        // A number: read digits and the decimal point.
        var start = position;

        while (position < text.Length && (char.IsAsciiDigit(text[position]) || text[position] == '.'))
        {
            position++;
        }

        var digits = text.Substring(start, position - start);

        if (!decimal.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
        {
            throw new FormatException("Use only numbers, + - * / and parentheses.");
        }

        return number;
    }
}
