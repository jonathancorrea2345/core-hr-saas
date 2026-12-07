using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Infrastructure.Organization;

public enum PositionStatus
{
    Done,

    /// <summary>Some employee uses the position, so it cannot be deleted.</summary>
    InUse,

    /// <summary>No such position in the company: one of another company is as missing as one that does not exist.</summary>
    NotFound,

    /// <summary>Another position of the company already has this name.</summary>
    DuplicateName,
}

public sealed record PositionResult(PositionStatus Status, Position? Position = null);

/// <summary>What HR does to the positions of its company.</summary>
public sealed class PositionAdministration(MutableTenantContext tenant, CoreHrDbContext context)
{
    private const string NameIndex = "ix_positions_name";

    public async Task<IReadOnlyList<Position>> ListAsync(CancellationToken cancellationToken) =>
        await context.Positions.AsNoTracking().OrderBy(position => EF.Functions.Collate(position.Name.ToLower(), Collations.Alphabetical)).ToListAsync(cancellationToken);

    /// <summary>Creates a position. The name must already be valid: the endpoint checks it.</summary>
    public async Task<PositionResult> CreateAsync(string name, CancellationToken cancellationToken)
    {
        var position = Position.Create(CompanyId(), name, DateTimeOffset.UtcNow);
        context.Positions.Add(position);

        var status = await SaveAsync(cancellationToken);

        return new PositionResult(status, status == PositionStatus.Done ? position : null);
    }

    /// <summary>Renames a position. The name must already be valid: the endpoint checks it.</summary>
    public async Task<PositionStatus> RenameAsync(Guid positionId, string name, CancellationToken cancellationToken)
    {
        var position = await FindAsync(positionId, cancellationToken);
        if (position is null)
        {
            return PositionStatus.NotFound;
        }

        position.Rename(name);

        return await SaveAsync(cancellationToken);
    }

    public async Task<PositionStatus> DeleteAsync(Guid positionId, CancellationToken cancellationToken)
    {
        var position = await FindAsync(positionId, cancellationToken);
        if (position is null)
        {
            return PositionStatus.NotFound;
        }

        context.Positions.Remove(position);

        return await SaveAsync(cancellationToken);
    }

    // A query, not a lookup by key: the tenant filter and Row-Level Security leave only this company's positions.
    private Task<Position?> FindAsync(Guid positionId, CancellationToken cancellationToken)
    {
        CompanyId();

        return context.Positions.SingleOrDefaultAsync(position => position.Id == positionId, cancellationToken);
    }

    private async Task<PositionStatus> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The position was deleted after it was found.
            return PositionStatus.NotFound;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.RestrictViolation or PostgresErrorCodes.ForeignKeyViolation,
            ConstraintName: "FK_employees_positions_tenant_id_position_id",
        })
        {
            return PositionStatus.InUse;
        }
        catch (DbUpdateException exception) when (IsDuplicateName(exception))
        {
            // The unique index decides, so two requests at the same moment cannot both win.
            return PositionStatus.DuplicateName;
        }

        return PositionStatus.Done;
    }

    private Guid CompanyId() =>
        tenant.TenantId ?? throw new InvalidOperationException("Administering positions needs the company of the caller.");

    // Only the name index means "duplicate name"; any other unique violation is not that.
    private static bool IsDuplicateName(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: NameIndex };
}

public static class PositionAdministrationExtensions
{
    /// <summary>Registers the service that keeps the positions of a company.</summary>
    public static IServiceCollection AddPositionAdministration(this IServiceCollection services) =>
        services.AddScoped<PositionAdministration>();
}
