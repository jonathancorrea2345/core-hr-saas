namespace CoreHr.Contracts.Employees;

/// <summary>The anonymization of an employee who left, as sent. The version is optional here so its absence can be named.</summary>
public sealed record AnonymizationRequest(int? Version);
