namespace CoreHr.Domain.Auditing;

/// <summary>Who changed what in a company, and when. An entry is never changed or deleted.</summary>
public sealed class AuditEntry
{
    public const string CompanyConfigured = "company.configured";
    public const string CompanySuspended = "company.suspended";
    public const string CompanyReactivated = "company.reactivated";
    public const string AccountInvited = "account.invited";
    public const string AccountDeactivated = "account.deactivated";
    public const string AccountRoleChanged = "account.role_changed";
    public const string DocumentTypeCreated = "document_type.created";
    public const string DocumentTypeRenamed = "document_type.renamed";
    public const string DocumentTypeDeleted = "document_type.deleted";
    public const string EmployeeCreated = "employee.created";
    public const string EmployeeEdited = "employee.edited";
    public const string EmployeeTerminated = "employee.terminated";
    public const string EmployeeRehired = "employee.rehired";
    public const string EmployeeTerminationAnnulled = "employee.termination_annulled";
    public const string EmployeePhotoChanged = "employee.photo_changed";
    public const string EmployeePhotoRemoved = "employee.photo_removed";
    public const string EmployeeDataExported = "employee.data_exported";
    public const string EmployeeAnonymized = "employee.anonymized";
    public const string NewsCreated = "news.created";
    public const string NewsEdited = "news.edited";
    public const string NewsDeleted = "news.deleted";

    // For EF Core.
    private AuditEntry()
    {
        Action = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid AccountId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public string Action { get; private set; }

    public string? Field { get; private set; }

    public string? OldValue { get; private set; }

    public string? NewValue { get; private set; }

    /// <summary>The record that changed, when the action is about one of many in the company.</summary>
    public Guid? SubjectId { get; private set; }

    public static AuditEntry Create(
        Guid tenantId,
        Guid accountId,
        DateTimeOffset occurredAt,
        string action,
        string? field = null,
        string? oldValue = null,
        string? newValue = null,
        Guid? subjectId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);

        return new AuditEntry
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            AccountId = accountId,
            OccurredAt = occurredAt.ToUniversalTime(),
            Action = action,
            Field = field,
            OldValue = oldValue,
            NewValue = newValue,
            SubjectId = subjectId,
        };
    }
}
