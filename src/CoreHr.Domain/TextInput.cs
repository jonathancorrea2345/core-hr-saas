using System.Globalization;
using System.Text;

namespace CoreHr.Domain;

/// <summary>How a typed text, such as a name or a document number, is cleaned before it is checked and kept.</summary>
internal static class TextInput
{
    /// <summary>
    /// The trimmed text in composed Unicode form, so two ways of writing an accent are the same text; or null when it
    /// is blank, longer than <paramref name="maxLength"/>, or holds a control character, half a character or a code
    /// point that is not a character.
    /// </summary>
    public static string? Clean(string? name, int maxLength)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Any(char.IsControl) || HasUnpairedSurrogate(trimmed)
            || trimmed.EnumerateRunes().Any(IsNoncharacter))
        {
            return null;
        }

        var composed = trimmed.Normalize(NormalizationForm.FormC);

        return composed.Length <= maxLength ? composed : null;
    }

    /// <summary>
    /// <see cref="Clean"/> for a text of several lines: line breaks (any kind) become \n and tabs stay, and every other
    /// control character is refused. The length counts the characters of the cleaned text.
    /// </summary>
    public static string? CleanMultiline(string? text, int maxLength)
    {
        var trimmed = text?.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\u2028', '\n').Replace('\u2029', '\n').Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Any(character => char.IsControl(character) && character is not ('\n' or '\t'))
            || HasUnpairedSurrogate(trimmed) || trimmed.EnumerateRunes().Any(IsNoncharacter))
        {
            return null;
        }

        var composed = trimmed.Normalize(NormalizationForm.FormC);

        return composed.Length <= maxLength ? composed : null;
    }

    /// <summary>
    /// <see cref="Clean"/> for a value that must be unique, such as a document number or an email: the invisible format
    /// characters that come along when pasting are dropped, so they cannot make two equal values look different.
    /// </summary>
    public static string? CleanIdentifier(string? value, int maxLength)
    {
        if (Clean(value, int.MaxValue) is not { } cleaned)
        {
            return null;
        }

        var visible = cleaned.EnumerateRunes().Where(rune => Rune.GetUnicodeCategory(rune) != UnicodeCategory.Format);

        return Clean(string.Concat(visible), maxLength);
    }

    /// <summary>
    /// The form in which cleaned text is compared when searching: lower case and without accents or other marks.
    /// </summary>
    public static string Searchable(string cleaned)
    {
        var letters = cleaned.Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark);

        return string.Concat(letters).Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    // Unicode reserves these for internal use; normalizing U+FFFE throws.
    private static bool IsNoncharacter(Rune rune) =>
        rune.Value is >= 0xFDD0 and <= 0xFDEF || (rune.Value & 0xFFFE) == 0xFFFE;

    private static bool HasUnpairedSurrogate(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (char.IsSurrogatePair(value, index))
            {
                index++;
            }
            else if (char.IsSurrogate(value[index]))
            {
                return true;
            }
        }

        return false;
    }
}
