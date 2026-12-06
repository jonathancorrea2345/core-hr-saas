using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CoreHr.Infrastructure.Accounts;

/// <summary>
/// The codes of the password recovery links. Identity shares one lifetime between all the providers that use the
/// same options class, so this one has its own: a link of another purpose can last longer without changing this.
/// </summary>
public sealed class PasswordRecoveryTokenProvider(
    IDataProtectionProvider dataProtectionProvider,
    IOptions<PasswordRecoveryTokenProviderOptions> options,
    ILogger<DataProtectorTokenProvider<Account>> logger)
    : DataProtectorTokenProvider<Account>(dataProtectionProvider, options, logger);

public sealed class PasswordRecoveryTokenProviderOptions : DataProtectionTokenProviderOptions
{
    public const string ProviderName = "PasswordRecovery";

    public PasswordRecoveryTokenProviderOptions()
    {
        Name = ProviderName;
        TokenLifespan = TimeSpan.FromHours(1);
    }
}
