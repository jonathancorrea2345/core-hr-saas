namespace CoreHr.Domain.Organization;

public sealed class Department
{
    public const int MaxNameLength = 100;

    private Department(Guid id, Guid tenantId, string name, Guid? parentId, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        ParentId = parentId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Name { get; private set; }

    public Guid? ParentId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Department Create(Guid tenantId, string name, DateTimeOffset now, Department? parent = null)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A tenant is required.", nameof(tenantId));
        }

        var validName = ValidName(name);

        if (parent is not null && parent.TenantId != tenantId)
        {
            throw new ArgumentException("The parent belongs to another tenant.", nameof(parent));
        }

        return new Department(Guid.CreateVersion7(), tenantId, validName, parent?.Id, now.ToUniversalTime());
    }

    /// <summary>Gives the department another name: required, trimmed and at most <see cref="MaxNameLength"/> characters.</summary>
    public void Rename(string name) => Name = ValidName(name);

    /// <summary>
    /// Puts the department under another one, or at the top when <paramref name="parentId"/> is null. The tree must
    /// stay without cycles: <paramref name="parentOf"/> answers the parent of any department of the company.
    /// </summary>
    public void MoveTo(Guid? parentId, Func<Guid, Guid?> parentOf)
    {
        if (Hierarchy.WouldCreateCycle(Id, parentId, parentOf))
        {
            throw new InvalidOperationException("A department cannot be moved under itself or under one of its descendants.");
        }

        ParentId = parentId;
    }

    /// <summary>
    /// The name of a department preceded by those of its parents, as "Operations / Warehouse": on its own a name is
    /// only unique among siblings. <paramref name="departments"/> holds every department of the company.
    /// </summary>
    public static string PathOf(Guid departmentId, IReadOnlyDictionary<Guid, Department> departments)
    {
        var department = departments[departmentId];

        return department.ParentId is { } parentId
            ? $"{PathOf(parentId, departments)} / {department.Name}"
            : department.Name;
    }

    /// <summary>Whether a name is acceptable: not blank, without control characters and at most <see cref="MaxNameLength"/> characters.</summary>
    public static bool IsValidName(string? name) => TextInput.Clean(name, MaxNameLength) is not null;

    private static string ValidName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return TextInput.Clean(name, MaxNameLength) ?? throw new ArgumentException(
            $"The name has at most {MaxNameLength} characters and no control characters.", nameof(name));
    }
}
