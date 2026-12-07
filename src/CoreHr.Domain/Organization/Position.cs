namespace CoreHr.Domain.Organization;

public sealed class Position
{
    public const int MaxNameLength = 100;

    private Position(Guid id, Guid tenantId, string name, DateTimeOffset createdAt)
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

    public static Position Create(Guid tenantId, string name, DateTimeOffset now)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A tenant is required.", nameof(tenantId));
        }

        return new Position(Guid.CreateVersion7(), tenantId, ValidName(name), now.ToUniversalTime());
    }

    /// <summary>Gives the position another name: required, trimmed and at most <see cref="MaxNameLength"/> characters.</summary>
    public void Rename(string name) => Name = ValidName(name);

    /// <summary>Whether a name is acceptable: not blank, without control characters and at most <see cref="MaxNameLength"/> characters.</summary>
    public static bool IsValidName(string? name) => OrganizationName.Clean(name, MaxNameLength) is not null;

    private static string ValidName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return OrganizationName.Clean(name, MaxNameLength) ?? throw new ArgumentException(
            $"The name has at most {MaxNameLength} characters and no control characters.", nameof(name));
    }
}
