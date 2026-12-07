namespace CoreHr.Domain.Organization;

/// <summary>A kind of identity document a company accepts from its employees.</summary>
public sealed class IdentityDocumentType
{
    public const int MaxNameLength = 100;

    private IdentityDocumentType(Guid id, Guid tenantId, string name, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static IdentityDocumentType Create(Guid tenantId, string name, DateTimeOffset now)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A tenant is required.", nameof(tenantId));
        }

        var cleaned = OrganizationName.Clean(name, MaxNameLength) ?? throw new ArgumentException(
            $"The name is required, has at most {MaxNameLength} characters and no control characters.", nameof(name));

        return new IdentityDocumentType(Guid.CreateVersion7(), tenantId, cleaned, now.ToUniversalTime());
    }

    /// <summary>What every company starts with, named in its default language.</summary>
    public static IReadOnlyList<IdentityDocumentType> Defaults(Guid tenantId, string language, DateTimeOffset now)
    {
        string[] names = string.Equals(language, "es", StringComparison.OrdinalIgnoreCase)
            ? ["Documento nacional de identidad", "Pasaporte"]
            : ["National ID", "Passport"];

        return [.. names.Select(name => Create(tenantId, name, now))];
    }
}
