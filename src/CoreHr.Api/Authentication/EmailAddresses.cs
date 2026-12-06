namespace CoreHr.Api.Authentication;

internal static class EmailAddresses
{
    /// <summary>True for exactly one address, as typed: no list, no display name, no text around it.</summary>
    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && System.Net.Mail.MailAddress.TryCreate(value.Trim(), out var address)
        && address.Address == value.Trim();
}
