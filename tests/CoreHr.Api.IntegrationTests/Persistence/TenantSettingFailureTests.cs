using CoreHr.Application.Tenancy;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Api.IntegrationTests.Persistence;

public class TenantSettingFailureTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_connection_whose_tenant_could_not_be_set_is_not_left_open(bool async)
    {
        var tenant = new FailingOnceTenantContext(Guid.NewGuid());
        await using var context = new CoreHrDbContext(
            new DbContextOptionsBuilder<CoreHrDbContext>().UseNpgsql(database.AppConnectionString).Options,
            tenant);

        await Assert.ThrowsAnyAsync<Exception>(() => OpenAsync(context, async));

        Assert.Equal(System.Data.ConnectionState.Closed, context.Database.GetDbConnection().State);

        await OpenAsync(context, async);
        var setting = await context.Database
            .SqlQuery<string>($"SELECT current_setting('app.tenant_id', true) AS \"Value\"")
            .ToListAsync();

        Assert.Equal(tenant.Id.ToString(), setting.Single());
    }

    private static async Task OpenAsync(DbContext context, bool async)
    {
        if (async)
        {
            await context.Database.OpenConnectionAsync();
        }
        else
        {
            context.Database.OpenConnection();
        }
    }

    private sealed class FailingOnceTenantContext(Guid id) : ITenantContext
    {
        private bool _failed;

        public Guid Id => id;

        public Guid? TenantId
        {
            get
            {
                if (_failed)
                {
                    return id;
                }

                _failed = true;
                throw new OperationCanceledException("The tenant could not be set.");
            }
        }
    }
}
