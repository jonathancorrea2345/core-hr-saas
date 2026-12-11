using System.Net;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Contracts.Authentication;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Demo;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

/// <summary>Demo data that finds something already in place must not stop the API from starting.</summary>
public class DemoDataConflictTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);

    public async Task InitializeAsync() => await ExecuteAsync("TRUNCATE accounts, departments, companies CASCADE");

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task A_company_with_the_same_identifier_but_another_id_is_left_alone()
    {
        var existing = Company.Create("harbor-analytics", "Not the demo", "UTC", "en", Now);
        await using (var context = database.CreateAppContext(existing.Id))
        {
            context.Add(existing);
            await context.SaveChangesAsync();
        }

        await using var api = CreateApi();

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(api, "admin@andina.example")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(api, "admin@harbor.example")).StatusCode);
        Assert.Equal("Not the demo", await ScalarAsync("SELECT name FROM companies WHERE identifier = 'harbor-analytics'"));
        Assert.Equal(1L, await CountAsync("SELECT count(*) FROM companies WHERE identifier = 'harbor-analytics'"));
    }

    [Fact]
    public async Task An_email_that_already_belongs_to_another_company_is_left_alone()
    {
        var other = Company.Create("other-company", "Other", "UTC", "en", Now);
        var taken = Account.Create("admin@andina.example", AccountRole.CompanyAdmin, other.Id);
        taken.PasswordHash = "not-a-real-hash";
        await using (var context = database.CreateAppContext(other.Id))
        {
            context.AddRange(other, taken);
            await context.SaveChangesAsync();
        }

        await using var api = CreateApi();

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(api, "admin@harbor.example")).StatusCode);
        Assert.Equal(1L, await CountAsync("SELECT count(*) FROM accounts WHERE email = 'admin@andina.example'"));
    }

    [Fact]
    public async Task Instances_starting_together_all_start_and_load_the_data_once()
    {
        // Several, because two take turns by luck often enough to hide a deadlock between them.
        var instances = Enumerable.Range(0, 10).Select(_ => CreateApi()).ToList();
        try
        {
            await Task.WhenAll(instances.Select(instance => Task.Run(() => instance.CreateClient())));
        }
        finally
        {
            foreach (var instance in instances)
            {
                await instance.DisposeAsync();
            }
        }

        Assert.Equal(2L, await CountAsync("SELECT count(*) FROM companies WHERE identifier IN ('andina-logistica','harbor-analytics')"));
        Assert.Equal(3L, await CountAsync("SELECT count(*) FROM accounts WHERE email LIKE '%.example'"));
        Assert.Equal(8L, await CountAsync("SELECT count(*) FROM departments"));
        Assert.Equal(3L, await CountAsync("SELECT count(*) FROM news_items WHERE tenant_id = (SELECT id FROM companies WHERE identifier = 'andina-logistica')"));
        Assert.Equal(3L, await CountAsync("SELECT count(*) FROM news_items WHERE tenant_id = (SELECT id FROM companies WHERE identifier = 'harbor-analytics')"));
        Assert.Equal(2L, await CountAsync("SELECT count(*) FROM news_images"));
        Assert.Equal(8L, await CountAsync("SELECT count(*) FROM positions"));
        Assert.Equal(36L, await CountAsync("SELECT count(*) FROM employees"));
    }

    private WebApplicationFactory<Program> CreateApi() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            .UseSetting("DemoData:Enabled", "true"));

    private static Task<HttpResponseMessage> LoginAsync(WebApplicationFactory<Program> api, string email) =>
        api.CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest(email, PublicDemoPasswords.Company));

    private async Task<long> CountAsync(string sql) => (long)(await ScalarObjectAsync(sql))!;

    private async Task<string> ScalarAsync(string sql) => (string)(await ScalarObjectAsync(sql))!;

    private async Task<object?> ScalarObjectAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
