using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Components.Pages;

/// <summary>What is typed in the termination form, as text, so a rejection can give it all back. The API validates it.</summary>
public sealed class TerminationForm
{
    /// <summary>The reasons the API accepts, in the order they are offered.</summary>
    public static readonly IReadOnlyList<string> Reasons = ["resignation", "dismissal", "contract_end", "retirement", "death", "other"];

    public string? TerminatedOn { get; set; }

    public string? Reason { get; set; }

    public string? NewManagerEmail { get; set; }

    /// <summary>The version the form was filled from; a rejection keeps it.</summary>
    public int? Version { get; set; }

    public TerminationRequest ToRequest() => new(
        DateOnly.TryParseExact(TerminatedOn, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) ? date : null,
        Reason,
        Version,
        string.IsNullOrWhiteSpace(NewManagerEmail) ? null : NewManagerEmail.Trim());
}
