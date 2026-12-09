using System.Text.Json.Serialization;

namespace CoreHr.Contracts.Employees;

/// <summary>
/// The termination of an employee as sent. Everything is optional here so a missing field can be named.
/// <paramref name="Reason"/> is one of resignation, dismissal, contract_end, retirement, death or other.
/// <paramref name="NewManagerEmail"/> is the work email of who takes the direct reports, and is required when there are any.
/// </summary>
public sealed record TerminationRequest(
    [property: JsonConverter(typeof(UnreadableAsMissingDate))] DateOnly? TerminatedOn,
    string? Reason,
    int? Version = null,
    string? NewManagerEmail = null);
