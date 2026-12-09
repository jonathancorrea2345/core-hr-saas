using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Infrastructure.Employees;

/// <summary>What was found when a photo was asked for.</summary>
public enum PhotoReadStatus
{
    NotFound,
    NotModified,
    Found,
}

/// <summary>The photo, or only that it has not changed. <see cref="ETag"/> is a quoted validator of this version of the photo.</summary>
public sealed record PhotoRead(PhotoReadStatus Status, string? ContentType = null, byte[]? Data = null, string? ETag = null);

/// <summary>
/// The photo of a colleague. The company comes from the signed-in account, and whoever is not active in it, has no photo
/// or belongs to another company is simply not found, so the three cannot be told apart.
/// </summary>
public sealed class EmployeePhotoReader(MutableTenantContext tenant, CoreHrDbContext context)
{
    /// <param name="employeeId">The employee whose photo is asked for.</param>
    /// <param name="knownETag">The validator the caller already holds, if any; the bytes are not read when it still matches.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<PhotoRead> ReadAsync(Guid employeeId, string? knownETag, CancellationToken cancellationToken)
    {
        _ = tenant.TenantId ?? throw new InvalidOperationException("Reading a photo needs the company of the caller.");

        // The tenant filter and Row-Level Security leave only the employees and photos of the company.
        var version = await context.EmployeePhotos.AsNoTracking()
            .Where(photo => photo.EmployeeId == employeeId
                && context.Employees.Any(employee => employee.Id == employeeId && employee.TerminatedOn == null))
            .Select(photo => new { photo.ContentType, photo.UpdatedAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (version is null)
        {
            return new PhotoRead(PhotoReadStatus.NotFound);
        }

        var eTag = $"\"{version.UpdatedAt.UtcTicks:x}\"";
        if (knownETag == eTag)
        {
            return new PhotoRead(PhotoReadStatus.NotModified, ETag: eTag);
        }

        var data = await context.EmployeePhotos.AsNoTracking()
            .Where(photo => photo.EmployeeId == employeeId)
            .Select(photo => photo.Data)
            .SingleOrDefaultAsync(cancellationToken);

        return data is null ? new PhotoRead(PhotoReadStatus.NotFound) : new PhotoRead(PhotoReadStatus.Found, version.ContentType, data, eTag);
    }
}

public static class EmployeePhotoReaderExtensions
{
    /// <summary>Registers the reading of the photos of the company.</summary>
    public static IServiceCollection AddEmployeePhotoReader(this IServiceCollection services) => services.AddScoped<EmployeePhotoReader>();
}
