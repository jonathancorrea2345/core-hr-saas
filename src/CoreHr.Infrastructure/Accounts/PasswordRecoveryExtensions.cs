using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Infrastructure.Accounts;

public static class PasswordRecoveryExtensions
{
    /// <summary>
    /// Registers the password recovery: its own token provider (1 hour) as the one Identity uses for password resets,
    /// and the service that mails the link. Fails at startup when the address of the web is missing.
    /// </summary>
    public static IdentityBuilder AddPasswordRecovery(this IdentityBuilder builder, IConfiguration configuration)
    {
        var web = configuration.GetSection(WebOptions.SectionName).Get<WebOptions>() ?? new WebOptions();
        if (!Uri.TryCreate(web.BaseUrl, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("Web:BaseUrl is not configured or is not an absolute address.");
        }

        builder.Services.Configure<WebOptions>(configuration.GetSection(WebOptions.SectionName));
        builder.Services.Configure<IdentityOptions>(options =>
            options.Tokens.PasswordResetTokenProvider = PasswordRecoveryTokenProviderOptions.ProviderName);
        builder.Services.AddScoped<PasswordRecovery>();

        return builder.AddTokenProvider<PasswordRecoveryTokenProvider>(PasswordRecoveryTokenProviderOptions.ProviderName);
    }
}
