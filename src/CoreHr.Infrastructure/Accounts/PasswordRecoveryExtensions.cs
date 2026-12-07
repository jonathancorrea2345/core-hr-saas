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

public static class UserInvitationsExtensions
{
    /// <summary>Registers the invitations: their own token provider (7 days) and the service that invites. Needs the web address that <c>AddPasswordRecovery</c> already requires.</summary>
    public static IdentityBuilder AddUserInvitations(this IdentityBuilder builder)
    {
        builder.Services.AddScoped<UserInvitations>();

        return builder.AddTokenProvider<InvitationTokenProvider>(InvitationTokenProviderOptions.ProviderName);
    }
}

public static class UserAdministrationExtensions
{
    /// <summary>Registers the service that deactivates accounts and changes their role.</summary>
    public static IdentityBuilder AddUserAdministration(this IdentityBuilder builder)
    {
        builder.Services.AddScoped<UserAdministration>();

        return builder;
    }
}
