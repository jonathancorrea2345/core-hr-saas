namespace CoreHr.Infrastructure.Mail;

/// <summary>Where the mail goes out from: the <c>Mail</c> section of the configuration.</summary>
public sealed class MailOptions
{
    public const string SectionName = "Mail";

    public string Host { get; set; } = "";

    public int Port { get; set; } = 25;

    /// <summary>The address the messages come from.</summary>
    public string From { get; set; } = "";
}
