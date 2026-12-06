namespace CoreHr.Domain.Companies;

/// <summary>One configuration field that changed, named as its column, with the values before and after.</summary>
public sealed record CompanyChange(string Field, string OldValue, string NewValue);
