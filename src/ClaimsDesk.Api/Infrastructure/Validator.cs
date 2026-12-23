using System.Globalization;
using System.Text.RegularExpressions;

namespace ClaimsDesk.Api.Infrastructure;

/// <summary>Collects field errors, so a form shows all of them at once.</summary>
public sealed partial class Validator
{
    private readonly Dictionary<string, string[]> _errors = [];

    public Failure? Failure => _errors.Count == 0 ? null : new Failure.Invalid(_errors);

    public void Add(string field, string message) => _errors.TryAdd(field, [message]);

    /// <summary>Trims the text and checks its length.</summary>
    public string Text(string field, string? value, int min, int max)
    {
        var text = value?.Trim() ?? "";
        if (text.Length == 0)
        {
            Add(field, "This field is required.");
        }
        else if (text.EnumerateRunes().Count() < min) // Counted like PostgreSQL does.
        {
            Add(field, $"Write at least {min} characters.");
        }
        else if (text.Length > max)
        {
            Add(field, $"Use at most {max} characters.");
        }
        else if (text.Contains('\0'))
        {
            Add(field, "Remove the special character that can't be saved.");
        }

        return text;
    }

    /// <summary>Reads money sent as text, such as "1250.00". Never goes through a binary number.</summary>
    public decimal Money(string field, string? value, bool allowZero)
    {
        var text = value?.Trim() ?? "";
        if (text.Length == 0)
        {
            Add(field, "Enter an amount.");
            return 0;
        }

        if (!MoneyPattern().IsMatch(text))
        {
            Add(field, "Enter an amount in dollars, such as 1250.00, up to 9999999999.99.");
            return 0;
        }

        var amount = decimal.Parse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (amount == 0 && !allowZero)
        {
            Add(field, "The amount must be more than zero.");
        }

        return amount;
    }

    /// <summary>Matches a name exactly. Numbers and other spellings are refused.</summary>
    public T? Choice<T>(string field, string? value) where T : struct, Enum
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (Enum.GetNames<T>().Contains(value))
        {
            return Enum.Parse<T>(value);
        }

        Add(field, $"Use one of: {string.Join(", ", Enum.GetNames<T>())}.");
        return null;
    }

    [GeneratedRegex(@"\A[0-9]{1,10}(\.[0-9]{1,2})?\z")]
    private static partial Regex MoneyPattern();
}
