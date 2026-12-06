using CoreHr.Application.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Infrastructure.Mail;

public static class MailServiceCollectionExtensions
{
    /// <summary>Registers the SMTP sender. Fails at startup, not at the first mail, when the server is not configured.</summary>
    public static IServiceCollection AddSmtpMail(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(MailOptions.SectionName).Get<MailOptions>() ?? new MailOptions();
        if (string.IsNullOrWhiteSpace(options.Host) || string.IsNullOrWhiteSpace(options.From))
        {
            throw new InvalidOperationException("Mail:Host and Mail:From are not configured.");
        }

        services.Configure<MailOptions>(configuration.GetSection(MailOptions.SectionName));

        return services.AddSingleton<IMailSender, SmtpMailSender>();
    }
}
