using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Components.Pages;

/// <summary>What is typed in the rehire form, as text, so a rejection can give it all back. The API validates it.</summary>
public sealed class RehireForm
{
    public string? RehiredOn { get; set; }

    public string? PositionId { get; set; }

    public string? DepartmentId { get; set; }

    public string? ManagerEmail { get; set; }

    /// <summary>The version the form was filled from; a rejection keeps it.</summary>
    public int? Version { get; set; }

    public RehireRequest ToRequest() => new(
        DateOnly.TryParseExact(RehiredOn, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) ? date : null,
        Id(PositionId),
        Id(DepartmentId),
        string.IsNullOrWhiteSpace(ManagerEmail) ? null : ManagerEmail.Trim(),
        Version);

    private static Guid? Id(string? value) => Guid.TryParse(value, out var id) ? id : null;
}
