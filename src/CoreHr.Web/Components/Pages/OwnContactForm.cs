using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Components.Pages;

/// <summary>What is typed in the contact form of the own profile, as text, so a rejection can give it all back.</summary>
public sealed class OwnContactForm
{
    public string? Phone { get; set; }

    public string? PersonalEmail { get; set; }

    public string? Address { get; set; }

    /// <summary>The version the form was filled from; a rejection keeps it.</summary>
    public int? Version { get; set; }

    public static OwnContactForm From(EmployeeResponse own) => new()
    {
        Phone = own.Phone,
        PersonalEmail = own.PersonalEmail,
        Address = own.Address,
        Version = own.Version,
    };

    public ContactRequest ToRequest() => new(Phone, PersonalEmail, Address, Version);
}
