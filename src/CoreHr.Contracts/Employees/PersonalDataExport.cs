namespace CoreHr.Contracts.Employees;

/// <summary>
/// All the personal data kept about one employee, as the file they or HR download. Position, department and manager are
/// the current ones, so they are null for who left. The photo travels in base64.
/// </summary>
public sealed record PersonalDataExport(
    string FirstName,
    string LastName,
    string DocumentType,
    string DocumentNumber,
    string WorkEmail,
    string? PersonalEmail,
    string? Phone,
    string? Address,
    DateOnly HireDate,
    DateOnly? TerminatedOn,
    string? Position,
    string? Department,
    string? Manager,
    IReadOnlyList<ExportedAssignment> History,
    IReadOnlyList<ExportedTermination> Terminations,
    ExportedPhoto? Photo,
    IReadOnlyList<ExportedAccount> Accounts);

/// <summary>A position, department and manager the employee had, from the day it took effect.</summary>
public sealed record ExportedAssignment(DateOnly EffectiveFrom, string Position, string Department, string? Manager);

/// <param name="Reason">One of resignation, dismissal, contract_end, retirement, death or other.</param>
/// <param name="RehiredOn">Null when the employee has not come back from this one.</param>
public sealed record ExportedTermination(DateOnly TerminatedOn, string Reason, DateOnly? RehiredOn);

public sealed record ExportedPhoto(string ContentType, byte[] Data);

/// <param name="Status">"active", "pending" (invited, without a password yet) or "deactivated".</param>
public sealed record ExportedAccount(string Email, string Role, string Status);
