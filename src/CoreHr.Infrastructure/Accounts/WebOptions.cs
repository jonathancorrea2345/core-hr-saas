using System.Buffers.Text;
using System.Text;

namespace CoreHr.Infrastructure.Accounts;

/// <summary>Where the web lives, to write links to it in the mail: the <c>Web</c> section of the configuration.</summary>
public sealed class WebOptions
{
    public const string SectionName = "Web";

    public string BaseUrl { get; set; } = "";

    /// <summary>
    /// A link to a page of the web with the email and the code of a token. The base address comes from the
    /// configuration, never from the request, so a forged Host cannot redirect the link; the code travels as Base64 of URL.
    /// </summary>
    public string LinkTo(string path, string email, string code) =>
        $"{BaseUrl.TrimEnd('/')}{path}?email={Uri.EscapeDataString(email)}&token={Base64Url.EncodeToString(Encoding.UTF8.GetBytes(code))}";
}
