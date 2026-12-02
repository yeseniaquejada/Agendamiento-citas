using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Agendamiento.Domain.ValueObjects;

/// <summary>URL-safe identifier of a business, for example <c>barberia-el-poblado</c>.</summary>
public sealed partial record Slug
{
    public const int MinLength = 3;
    public const int MaxLength = 80;

    private Slug(string value) => Value = value;

    public string Value { get; }

    /// <summary>Builds a slug from free text: removes accents, lowercases and joins words with "-".</summary>
    public static Slug FromText(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var normalized = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }

        var value = MultipleDashes().Replace(builder.ToString(), "-").Trim('-');
        if (value.Length > MaxLength)
        {
            value = value[..MaxLength].TrimEnd('-');
        }

        return IsValid(value)
            ? new Slug(value)
            : throw new ArgumentException($"Cannot build a slug from '{text}'.", nameof(text));
    }

    public static bool IsValid(string? value) =>
        value is { Length: >= MinLength and <= MaxLength } && ValidSlug().IsMatch(value);

    public override string ToString() => Value;

    [GeneratedRegex("-{2,}")]
    private static partial Regex MultipleDashes();

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex ValidSlug();
}
