using System.Text.RegularExpressions;

namespace CoreHr.Web.News;

/// <summary>A stretch of the text of a piece of news: plain text, or a web address that becomes a link.</summary>
/// <param name="Text">What is shown.</param>
/// <param name="Url">The address the text links to, or null when it is plain text.</param>
internal sealed record NewsSegment(string Text, string? Url = null);

/// <summary>
/// Finds the web addresses in the text of a piece of news. Only <c>http://</c> and <c>https://</c> become links; the rest,
/// markup and other schemes included, stays text for the page to show as it is written.
/// </summary>
internal static partial class NewsText
{
    public static IReadOnlyList<NewsSegment> Parse(string text)
    {
        var segments = new List<NewsSegment>();
        var position = 0;
        foreach (Match candidate in Candidate().Matches(text))
        {
            var address = WithoutTrailingPunctuation(candidate.Value);
            if (!IsLinkable(address))
            {
                continue;
            }

            if (candidate.Index > position)
            {
                segments.Add(new NewsSegment(text[position..candidate.Index]));
            }

            segments.Add(new NewsSegment(address, address));
            position = candidate.Index + address.Length;
        }

        if (position < text.Length)
        {
            segments.Add(new NewsSegment(text[position..]));
        }

        return segments;
    }

    // Whatever follows the address up to a space, a quote or an angle bracket; it is checked afterwards.
    [GeneratedRegex("""https?://[^\s<>"']*""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Candidate();

    // A full stop, a comma or a closing parenthesis that ends a sentence is not part of the address.
    private static string WithoutTrailingPunctuation(string address)
    {
        var end = address.Length;
        while (end > 0)
        {
            var last = address[end - 1];
            var closesAnother = last == ')' && address.AsSpan(0, end).Count(')') > address.AsSpan(0, end).Count('(');
            if (last is '.' or ',' or ';' or ':' or '!' or '?' || closesAnother)
            {
                end--;
                continue;
            }

            break;
        }

        return address[..end];
    }

    private static bool IsLinkable(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && uri.Host.Length > 0;
}
