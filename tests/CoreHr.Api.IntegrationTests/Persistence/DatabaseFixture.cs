using CoreHr.Application.Tenancy;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace CoreHr.Api.IntegrationTests.Persistence;

/// <summary>A real PostgreSQL with the production roles and migrations applied.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private const string RolePassword = "integration-tests-only";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public string AdminConnectionString => _container.GetConnectionString();

    public string AppConnectionString => ConnectionStringFor("corehr_app");

    public CoreHrDbContext CreateAppContext(Guid? tenantId = null, string? connectionString = null) =>
        CreateContext(connectionString ?? AppConnectionString, tenantId);

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        var rolesScript = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "init-roles.sql"));
        await ExecuteAsync(AdminConnectionString, rolesScript);
        await ExecuteAsync(
            AdminConnectionString,
            $"ALTER ROLE corehr_migrator PASSWORD '{RolePassword}'; ALTER ROLE corehr_app PASSWORD '{RolePassword}';");

        await using var migrationContext = CreateContext(ConnectionStringFor("corehr_migrator"));
        await migrationContext.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    private string ConnectionStringFor(string role) =>
        new NpgsqlConnectionStringBuilder(AdminConnectionString) { Username = role, Password = RolePassword }
            .ConnectionString;

    public static CoreHrDbContext CreateContext(string connectionString, Guid? tenantId = null) =>
        new(
            new DbContextOptionsBuilder<CoreHrDbContext>().UseNpgsql(connectionString).Options,
            new FixedTenantContext(tenantId));

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

internal sealed record FixedTenantContext(Guid? TenantId) : ITenantContext;
