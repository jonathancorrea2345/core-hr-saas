namespace CoreHr.Infrastructure.Accounts;

/// <summary>Where the web lives, to write links to it in the mail: the <c>Web</c> section of the configuration.</summary>
public sealed class WebOptions
{
    public const string SectionName = "Web";

    public string BaseUrl { get; set; } = "";
}
