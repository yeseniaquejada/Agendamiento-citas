using System.Diagnostics.CodeAnalysis;

namespace Agendamiento.Domain.ValueObjects;

/// <summary>Phone number normalized to E.164 (for example <c>+573001234567</c>). Colombia is the default country.</summary>
public sealed record PhoneNumber
{
    private PhoneNumber(string e164) => Value = e164;

    public string Value { get; }

    /// <summary>
    /// Accepts "300 123 4567", "(300) 123-4567", "573001234567", "+57 300 123 4567"
    /// or any international number written with a leading "+".
    /// </summary>
    public static bool TryParse(string? input, [NotNullWhen(true)] out PhoneNumber? phone)
    {
        phone = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var trimmed = input.Trim();
        var hasPlus = trimmed.StartsWith('+');
        var digits = new string(trimmed.Where(char.IsAsciiDigit).ToArray());

        // Only digits and common separators are allowed.
        if (trimmed.Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '-' or '(' or ')' or '.' or '+')))
        {
            return false;
        }

        string e164;
        if (hasPlus)
        {
            e164 = "+" + digits;
        }
        else if (digits.Length == 10 && (digits[0] == '3' || digits[0] == '6'))
        {
            // Colombian mobile (3xx) or landline (60x) without country code.
            e164 = "+57" + digits;
        }
        else if (digits.Length == 12 && digits.StartsWith("57", StringComparison.Ordinal))
        {
            e164 = "+" + digits;
        }
        else
        {
            return false;
        }

        // E.164: up to 15 digits, country code never starts with 0.
        var significant = e164.Length - 1;
        if (significant is < 8 or > 15 || e164[1] == '0')
        {
            return false;
        }

        if (e164.StartsWith("+57", StringComparison.Ordinal) && significant != 12)
        {
            return false;
        }

        phone = new PhoneNumber(e164);
        return true;
    }

    public static PhoneNumber Parse(string input) =>
        TryParse(input, out var phone) ? phone : throw new FormatException($"'{input}' is not a valid phone number.");

    public override string ToString() => Value;
}
