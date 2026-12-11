using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.Employees;

internal static class PhotoLock
{
    /// <summary>Makes whoever writes the photo of this employee wait until the current transaction ends.</summary>
    public static Task LockPhotoOfAsync(this CoreHrDbContext context, Guid employeeId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({employeeId.ToString()}, 0))", cancellationToken);
}
