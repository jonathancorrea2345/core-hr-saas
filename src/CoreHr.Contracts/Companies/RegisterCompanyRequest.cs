namespace CoreHr.Contracts.Companies;

/// <summary>
/// A new company and the initial password of its Company Admin, who must change it at first sign-in.
/// The language is "es" or "en".
/// </summary>
public sealed record RegisterCompanyRequest(
    string Identifier,
    string Name,
    string TimeZone,
    string DefaultLanguage,
    string AdminEmail,
    string AdminPassword);
