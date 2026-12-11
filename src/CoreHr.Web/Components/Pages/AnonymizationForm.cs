using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Components.Pages;

/// <summary>What the confirmation of an anonymization sends: the version of the record the person was looking at.</summary>
public sealed class AnonymizationForm
{
    public int? Version { get; set; }

    internal AnonymizationRequest ToRequest() => new(Version);
}
