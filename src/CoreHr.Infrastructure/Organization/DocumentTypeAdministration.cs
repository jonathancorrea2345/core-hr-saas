using CoreHr.Domain.Auditing;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Infrastructure.Organization;

public enum DocumentTypeStatus
{
    Done,

    /// <summary>Some employee uses the type, so it cannot be deleted.</summary>
    InUse,

    /// <summary>No such type in the company: one of another company is as missing as one that does not exist.</summary>
    NotFound,

    /// <summary>Another type of the company already has this name.</summary>
    DuplicateName,
}

public sealed record DocumentTypeResult(DocumentTypeStatus Status, IdentityDocumentType? Type = null);

/// <summary>
/// What a company does to its identity document types. Each change and its audit entry are saved together.
/// The caller must have checked the role of the account.
/// </summary>
public sealed class DocumentTypeAdministration(MutableTenantContext tenant, CoreHrDbContext context)
{
    private const string NameIndex = "ix_identity_document_types_name";
    private const string NameField = "name";

    public async Task<IReadOnlyList<IdentityDocumentType>> ListAsync(CancellationToken cancellationToken) =>
        await context.IdentityDocumentTypes.AsNoTracking()
            .OrderBy(type => EF.Functions.Collate(type.Name.ToLower(), Collations.Alphabetical))
            .ToListAsync(cancellationToken);

    /// <summary>Creates a type. The name must already be valid: the endpoint checks it.</summary>
    public async Task<DocumentTypeResult> CreateAsync(Guid accountId, string name, CancellationToken cancellationToken)
    {
        var type = IdentityDocumentType.Create(CompanyId(), name, DateTimeOffset.UtcNow);
        context.IdentityDocumentTypes.Add(type);
        Record(accountId, AuditEntry.DocumentTypeCreated, type.Id, oldName: null, newName: type.Name);

        var status = await SaveAsync(cancellationToken);

        return new DocumentTypeResult(status, status == DocumentTypeStatus.Done ? type : null);
    }

    /// <summary>Renames a type. The name must already be valid: the endpoint checks it.</summary>
    public async Task<DocumentTypeStatus> RenameAsync(
        Guid accountId, Guid typeId, string name, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var type = await LockAsync(typeId, cancellationToken);
        if (type is null)
        {
            return DocumentTypeStatus.NotFound;
        }

        var oldName = type.Name;
        type.Rename(name);
        if (type.Name == oldName)
        {
            return DocumentTypeStatus.Done;
        }

        Record(accountId, AuditEntry.DocumentTypeRenamed, type.Id, oldName, type.Name);
        var status = await SaveAsync(cancellationToken);
        if (status == DocumentTypeStatus.Done)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return status;
    }

    public async Task<DocumentTypeStatus> DeleteAsync(Guid accountId, Guid typeId, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var type = await LockAsync(typeId, cancellationToken);
        if (type is null)
        {
            return DocumentTypeStatus.NotFound;
        }

        context.IdentityDocumentTypes.Remove(type);
        Record(accountId, AuditEntry.DocumentTypeDeleted, type.Id, type.Name, newName: null);
        var status = await SaveAsync(cancellationToken);
        if (status == DocumentTypeStatus.Done)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return status;
    }

    // The row stays locked until the change is saved, so the old name in the audit entry is the one it replaces.
    // The tenant filter and Row-Level Security leave only this company's types.
    private Task<IdentityDocumentType?> LockAsync(Guid typeId, CancellationToken cancellationToken)
    {
        CompanyId();

        return context.IdentityDocumentTypes
            .FromSql($"SELECT * FROM identity_document_types WHERE id = {typeId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
    }

    private void Record(Guid accountId, string action, Guid typeId, string? oldName, string? newName) =>
        context.AuditEntries.Add(AuditEntry.Create(
            CompanyId(), accountId, DateTimeOffset.UtcNow, action, NameField, oldName, newName, typeId));

    private async Task<DocumentTypeStatus> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.RestrictViolation or PostgresErrorCodes.ForeignKeyViolation,
            ConstraintName: "FK_employees_identity_document_types_tenant_id_document_type_id",
        })
        {
            return DocumentTypeStatus.InUse;
        }
        catch (DbUpdateException exception) when (IsDuplicateName(exception))
        {
            // The unique index decides, so two requests at the same moment cannot both win.
            return DocumentTypeStatus.DuplicateName;
        }

        return DocumentTypeStatus.Done;
    }

    private Guid CompanyId() =>
        tenant.TenantId ?? throw new InvalidOperationException("Administering document types needs the company of the caller.");

    private static bool IsDuplicateName(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: NameIndex };
}

public static class DocumentTypeAdministrationExtensions
{
    /// <summary>Registers the service that keeps the identity document types of a company.</summary>
    public static IServiceCollection AddDocumentTypeAdministration(this IServiceCollection services) =>
        services.AddScoped<DocumentTypeAdministration>();
}
