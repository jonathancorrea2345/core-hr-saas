using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.Companies;

public sealed record PlatformCompany(Guid Id, string Identifier, string Name, string Status, DateTimeOffset CreatedAt);

public enum CompanyStatusChange
{
    Changed,
    Unchanged,
    NotFound,
}

/// <summary>
/// What the Platform Admin may do with companies. It has no company of its own, so Row-Level Security would hide
/// them all; these restricted database functions are the only way across, and they return company data only.
/// The caller must have checked that the account is the Platform Admin.
/// </summary>
public sealed class PlatformCompanies(CoreHrDbContext context)
{
    public async Task<IReadOnlyList<PlatformCompany>> ListAsync(CancellationToken cancellationToken) =>
        await context.Database
            .SqlQuery<PlatformCompany>(
                $"SELECT id AS \"Id\", identifier AS \"Identifier\", name AS \"Name\", status AS \"Status\", created_at AS \"CreatedAt\" FROM list_companies()")
            .ToListAsync(cancellationToken);

    public Task<CompanyStatusChange> SuspendAsync(Guid companyId, Guid platformAccountId, CancellationToken cancellationToken) =>
        SetStatusAsync(companyId, CompanyStatus.Suspended, platformAccountId, cancellationToken);

    public Task<CompanyStatusChange> ReactivateAsync(Guid companyId, Guid platformAccountId, CancellationToken cancellationToken) =>
        SetStatusAsync(companyId, CompanyStatus.Active, platformAccountId, cancellationToken);

    private async Task<CompanyStatusChange> SetStatusAsync(
        Guid companyId,
        CompanyStatus status,
        Guid platformAccountId,
        CancellationToken cancellationToken)
    {
        var statusName = status.ToString();
        var occurredAt = DateTimeOffset.UtcNow;

        var result = await context.Database
            .SqlQuery<string>($"SELECT set_company_status({companyId}, {statusName}, {platformAccountId}, {occurredAt}) AS \"Value\"")
            .ToListAsync(cancellationToken);

        return result.Single() switch
        {
            "changed" => CompanyStatusChange.Changed,
            "unchanged" => CompanyStatusChange.Unchanged,
            "not_found" => CompanyStatusChange.NotFound,
            var other => throw new InvalidOperationException($"Unexpected result of set_company_status: {other}."),
        };
    }
}
