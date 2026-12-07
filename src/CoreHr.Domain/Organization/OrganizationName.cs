using System.Text;

namespace CoreHr.Domain.Organization;

/// <summary>How the name of a department or a position is cleaned before it is checked and kept.</summary>
internal static class OrganizationName
{
    /// <summary>
    /// The trimmed name in composed Unicode form, so two ways of writing an accent are the same name; or null when it
    /// is blank, longer than <paramref name="maxLength"/>, or holds a control character or half a character.
    /// </summary>
    public static string? Clean(string? name, int maxLength)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Any(char.IsControl) || HasUnpairedSurrogate(trimmed))
        {
            return null;
        }

        var composed = trimmed.Normalize(NormalizationForm.FormC);

        return composed.Length <= maxLength ? composed : null;
    }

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
