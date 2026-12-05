using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

public class RoleScriptTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task The_role_script_also_prepares_a_second_database_in_the_same_cluster()
    {
        await ExecuteAsync(database.AdminConnectionString, "CREATE DATABASE second");
        var second = new NpgsqlConnectionStringBuilder(database.AdminConnectionString) { Database = "second" }
            .ConnectionString;
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "init-roles.sql"));

        await ExecuteAsync(second, script);
        await ExecuteAsync(second, script);

        await using var connection = new NpgsqlConnection(second);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT has_schema_privilege('corehr_migrator', 'public', 'CREATE') " +
            "AND NOT has_schema_privilege('corehr_app', 'public', 'CREATE')",
            connection);
        Assert.True((bool)(await command.ExecuteScalarAsync())!);
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
