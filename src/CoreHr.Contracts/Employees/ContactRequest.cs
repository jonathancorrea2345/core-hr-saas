namespace CoreHr.Contracts.Employees;

/// <summary>
/// The only data of their own record that an employee may change, as sent. Everything is optional here so a missing
/// <paramref name="Version"/> can be named; a blank contact field removes the value. Any other field sent is ignored.
/// </summary>
public sealed record ContactRequest(string? Phone, string? PersonalEmail, string? Address, int? Version = null);
