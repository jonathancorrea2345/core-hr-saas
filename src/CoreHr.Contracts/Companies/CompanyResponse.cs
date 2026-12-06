namespace CoreHr.Contracts.Companies;

/// <summary>What the Platform Admin sees of a company: its identity and status, nothing of its data.</summary>
public sealed record CompanyResponse(Guid Id, string Identifier, string Name, string Status, DateTimeOffset CreatedAt);
