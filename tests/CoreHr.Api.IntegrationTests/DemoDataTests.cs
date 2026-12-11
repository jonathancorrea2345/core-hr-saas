using System.Net;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Contracts.Authentication;
using CoreHr.Infrastructure.Demo;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

public class DemoDataTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string StrongPassword = "Another-Strong-Pass-7";
    private const string PlatformAdminEmail = "platform@corehr.example";
    private const string AndinaAdminEmail = "admin@andina.example";
    private const string HarborAdminEmail = "admin@harbor.example";

    // Each test starts from an empty database, because they seed the same fixed companies.
    public async Task InitializeAsync()
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("TRUNCATE accounts, departments, companies CASCADE", connection);
        await command.ExecuteNonQueryAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task In_development_the_demo_uses_the_public_passwords_of_the_development_settings()
    {
        await using var api = CreateApi("Development");

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(api, PlatformAdminEmail, PublicDemoPasswords.PlatformAdmin)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(api, AndinaAdminEmail, PublicDemoPasswords.Company)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(api, HarborAdminEmail, PublicDemoPasswords.Company)).StatusCode);
    }

    [Fact]
    public async Task The_development_settings_hold_the_public_passwords()
    {
        await using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString));
        var configuration = api.Services.GetRequiredService<IConfiguration>();

        Assert.Equal(PublicDemoPasswords.PlatformAdmin, configuration["DemoData:PlatformAdminPassword"]);
        Assert.Equal(PublicDemoPasswords.Company, configuration["DemoData:CompanyPassword"]);
        Assert.NotEqual("true", configuration["DemoData:Enabled"]);
    }

    [Fact]
    public async Task The_two_companies_are_different_and_each_sees_only_itself()
    {
        await using var api = CreateApi("Development");

        var andina = await MeAsync(api, AndinaAdminEmail, PublicDemoPasswords.Company);
        var harbor = await MeAsync(api, HarborAdminEmail, PublicDemoPasswords.Company);
        var platform = await MeAsync(api, PlatformAdminEmail, PublicDemoPasswords.PlatformAdmin);

        Assert.Equal("Andina Logística S.A.", andina.CompanyName);
        Assert.Equal("Harbor Analytics Ltd", harbor.CompanyName);
        Assert.Null(platform.CompanyName);
        Assert.Equal("CompanyAdmin", andina.Role);
        Assert.Equal("PlatformAdmin", platform.Role);
    }

    [Fact]
    public async Task Starting_again_does_not_duplicate_data_or_change_passwords()
    {
        await using (var first = CreateApi("Production", StrongPassword, StrongPassword))
        {
            Assert.Equal(HttpStatusCode.OK, (await LoginAsync(first, AndinaAdminEmail, StrongPassword)).StatusCode);
        }

        await using var second = CreateApi("Production", "Different-Strong-Pass-8", "Different-Strong-Pass-8");

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(second, AndinaAdminEmail, StrongPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(second, AndinaAdminEmail, "Different-Strong-Pass-8")).StatusCode);
        Assert.Equal(3L, await CountAsync("SELECT count(*) FROM accounts WHERE email LIKE '%.example'"));
        Assert.Equal(2L, await CountAsync("SELECT count(*) FROM companies WHERE identifier IN ('andina-logistica','harbor-analytics')"));
    }

    [Fact]
    public async Task Outside_development_the_passwords_come_from_the_environment()
    {
        await using var api = CreateApi("Production", StrongPassword, StrongPassword);

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(api, PlatformAdminEmail, StrongPassword)).StatusCode);
    }

    [Theory]
    [InlineData("Production", null, StrongPassword, "DemoData:PlatformAdminPassword")]
    [InlineData("Production", StrongPassword, null, "DemoData:CompanyPassword")]
    [InlineData("Production", "", StrongPassword, "DemoData:PlatformAdminPassword")]
    public async Task A_missing_password_stops_the_api_and_names_the_setting(
        string environment,
        string? platformPassword,
        string? companyPassword,
        string setting)
    {
        await using var api = CreateApi(environment, platformPassword, companyPassword);

        var error = Assert.Throws<InvalidOperationException>(() => api.CreateClient());

        Assert.Contains(setting, error.Message);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task A_public_development_password_stops_the_api_outside_development(string environment)
    {
        await using var publicPlatform = CreateApi(environment, PublicDemoPasswords.PlatformAdmin, StrongPassword);
        await using var publicCompany = CreateApi(environment, StrongPassword, PublicDemoPasswords.Company);

        Assert.Throws<InvalidOperationException>(() => publicPlatform.CreateClient());
        Assert.Throws<InvalidOperationException>(() => publicCompany.CreateClient());
    }

    [Fact]
    public async Task Each_company_gets_a_small_department_tree_and_positions()
    {
        await using var api = CreateApi("Development");
        _ = api.CreateClient();

        foreach (var identifier in new[] { "andina-logistica", "harbor-analytics" })
        {
            var ofCompany = $"tenant_id = (SELECT id FROM companies WHERE identifier = '{identifier}')";
            Assert.Equal(2L, await CountAsync($"SELECT count(*) FROM departments WHERE parent_id IS NULL AND {ofCompany}"));
            Assert.Equal(2L, await CountAsync($"SELECT count(*) FROM departments WHERE parent_id IS NOT NULL AND {ofCompany}"));
            Assert.Equal(4L, await CountAsync($"SELECT count(*) FROM positions WHERE {ofCompany}"));
        }
    }

    [Fact]
    public async Task Starting_again_does_not_duplicate_departments_or_positions_whatever_their_letter_case()
    {
        await using (var first = CreateApi("Development"))
        {
            _ = first.CreateClient();
        }

        await ExecuteAsync("UPDATE departments SET name = upper(name); UPDATE positions SET name = upper(name)");

        await using var second = CreateApi("Development");
        _ = second.CreateClient();

        Assert.Equal(8L, await CountAsync("SELECT count(*) FROM departments"));
        Assert.Equal(8L, await CountAsync("SELECT count(*) FROM positions"));
    }

    [Fact]
    public async Task Starting_again_after_hr_moves_or_renames_a_demo_department_adds_none()
    {
        await using (var first = CreateApi("Development"))
        {
            _ = first.CreateClient();
        }

        await ExecuteAsync(
            "UPDATE departments SET parent_id = NULL WHERE name = 'Bodega';"
            + "UPDATE departments SET name = 'Gente' WHERE name = 'People'");

        await using var second = CreateApi("Development");
        _ = second.CreateClient();

        Assert.Equal(8L, await CountAsync("SELECT count(*) FROM departments"));
    }

    [Fact]
    public async Task Each_demo_company_starts_with_its_two_document_types_once()
    {
        await using (var first = CreateApi("Development"))
        {
            _ = first.CreateClient();
        }

        await using var second = CreateApi("Development");
        _ = second.CreateClient();

        Assert.Equal(4L, await CountAsync("SELECT count(*) FROM identity_document_types"));
        Assert.Equal(1L, await CountAsync("SELECT count(*) FROM identity_document_types WHERE name = 'Pasaporte'"));
        Assert.Equal(1L, await CountAsync("SELECT count(*) FROM identity_document_types WHERE name = 'Passport'"));
    }

    [Fact]
    public async Task Each_company_gets_three_levels_of_managers_and_starting_again_changes_nothing()
    {
        // Who has no manager, who reports to that person and who reports to those.
        const string levels =
            "WITH RECURSIVE tree AS (SELECT id, tenant_id, 1 AS level FROM employees WHERE manager_id IS NULL "
            + "UNION ALL SELECT e.id, e.tenant_id, t.level + 1 FROM employees e JOIN tree t ON e.manager_id = t.id) "
            + "SELECT count(*) FROM tree WHERE tenant_id = (SELECT id FROM companies WHERE identifier = '{0}') AND level = {1}";
        const string snapshot =
            "SELECT count(*) FROM employees e JOIN employee_assignments a ON a.employee_id = e.id "
            + "AND a.manager_id IS NOT DISTINCT FROM e.manager_id";

        await using (var api = CreateApi("Development"))
        {
            _ = api.CreateClient();
        }

        var first = await CountAsync(snapshot);
        await using var again = CreateApi("Development");
        _ = again.CreateClient();

        foreach (var identifier in new[] { "andina-logistica", "harbor-analytics" })
        {
            Assert.Equal(1L, await CountAsync(string.Format(levels, identifier, 1)));
            Assert.Equal(4L, await CountAsync(string.Format(levels, identifier, 2)));
            Assert.Equal(13L, await CountAsync(string.Format(levels, identifier, 3)));
            Assert.Equal(0L, await CountAsync(string.Format(levels, identifier, 4)));
        }

        // Every initial entry names the manager the employee has.
        Assert.Equal(36L, first);
        Assert.Equal(first, await CountAsync(snapshot));
        Assert.Equal(36L, await CountAsync("SELECT count(*) FROM employee_assignments"));
    }

    [Fact]
    public async Task Each_demo_employee_starts_its_history_with_what_it_has()
    {
        await using var api = CreateApi("Development");
        _ = api.CreateClient();

        Assert.NotEqual(0L, await CountAsync("SELECT count(*) FROM employees"));
        Assert.Equal(0L, await CountAsync(
            "SELECT count(*) FROM employees e WHERE NOT EXISTS (SELECT 1 FROM employee_assignments a "
            + "WHERE a.employee_id = e.id AND a.effective_from = e.hire_date AND a.position_id = e.position_id "
            + "AND a.department_id = e.department_id)"));
    }

    [Fact]
    public async Task Each_company_gets_its_employees_spread_over_departments_and_positions()
    {
        await using var api = CreateApi("Development");
        _ = api.CreateClient();

        foreach (var identifier in new[] { "andina-logistica", "harbor-analytics" })
        {
            var ofCompany = $"tenant_id = (SELECT id FROM companies WHERE identifier = '{identifier}')";
            Assert.InRange(await CountAsync($"SELECT count(*) FROM employees WHERE {ofCompany}"), 15L, 25L);
            Assert.Equal(4L, await CountAsync($"SELECT count(DISTINCT department_id) FROM employees WHERE {ofCompany}"));
            Assert.Equal(4L, await CountAsync($"SELECT count(DISTINCT position_id) FROM employees WHERE {ofCompany}"));
            Assert.Equal(2L, await CountAsync($"SELECT count(DISTINCT document_type_id) FROM employees WHERE {ofCompany}"));
        }

        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM employees WHERE work_email NOT LIKE '%.example'"));
    }

    [Fact]
    public async Task Starting_again_after_hr_edits_a_demo_employee_creates_and_changes_none()
    {
        await using (var first = CreateApi("Development"))
        {
            _ = first.CreateClient();
        }

        // An edit that frees the values the demo uses, so only the rule about existing employees stops a second load.
        await ExecuteAsync(
            "UPDATE employees SET work_email = 'edited-' || id || '@andina.example', document_number = 'EDITED-' || id");
        const string snapshot = "SELECT count(*) FROM employees WHERE document_number LIKE 'EDITED-%'";
        var edited = await CountAsync(snapshot);
        Assert.NotEqual(0L, edited);

        await using var second = CreateApi("Development");
        _ = second.CreateClient();

        Assert.Equal(edited, await CountAsync(snapshot));
        Assert.Equal(edited, await CountAsync("SELECT count(*) FROM employees"));
    }

    private const string NewsPerCompany =
        "SELECT count(*) FROM news_items WHERE tenant_id = (SELECT id FROM companies WHERE identifier = '{0}')";

    [Fact]
    public async Task Each_demo_company_gets_between_two_and_four_news_one_with_a_link_and_one_with_an_image()
    {
        await using var api = CreateApi("Development");
        _ = api.CreateClient();

        foreach (var identifier in new[] { "andina-logistica", "harbor-analytics" })
        {
            var tenant = $"tenant_id = (SELECT id FROM companies WHERE identifier = '{identifier}')";
            var total = await CountAsync($"SELECT count(*) FROM news_items WHERE {tenant}");

            Assert.InRange(total, 2L, 4L);
            Assert.True(await CountAsync($"SELECT count(*) FROM news_items WHERE {tenant} AND body LIKE '%https://%'") >= 1);
            Assert.True(await CountAsync($"SELECT count(*) FROM news_items WHERE {tenant} AND NOT body ~ '<[a-z]'") >= 1);
            // A real picture: the content type and the signature of the file agree, and it is within the limit.
            Assert.True(await CountAsync(
                $"SELECT count(*) FROM news_images WHERE {tenant} AND content_type = 'image/png' "
                + "AND substring(data from 1 for 8) = '\\x89504e470d0a1a0a'::bytea AND octet_length(data) <= 1048576") >= 1);
        }
    }

    [Fact]
    public async Task Each_demo_company_gets_its_news_in_its_own_language()
    {
        await using var api = CreateApi("Development");
        _ = api.CreateClient();

        var spanish = await CountAsync(
            "SELECT count(*) FROM news_items n JOIN companies c ON c.id = n.tenant_id WHERE c.identifier = 'andina-logistica' AND n.body LIKE '%Gracias%'");
        var english = await CountAsync(
            "SELECT count(*) FROM news_items n JOIN companies c ON c.id = n.tenant_id WHERE c.identifier = 'harbor-analytics' AND n.body LIKE '%Thanks%'");

        Assert.True(spanish >= 1);
        Assert.True(english >= 1);
    }

    [Fact]
    public async Task Starting_again_after_the_admin_edited_and_deleted_demo_news_creates_and_changes_none()
    {
        await using (var first = CreateApi("Development"))
        {
            _ = first.CreateClient();
        }

        await ExecuteAsync(
            "UPDATE news_items SET title = 'Edited by the admin' WHERE id IN (SELECT id FROM news_items ORDER BY id LIMIT 2)");
        await ExecuteAsync("DELETE FROM news_items WHERE id = (SELECT id FROM news_items WHERE title <> 'Edited by the admin' ORDER BY id LIMIT 1)");
        var remaining = await CountAsync("SELECT count(*) FROM news_items");
        var edited = await CountAsync("SELECT count(*) FROM news_items WHERE title = 'Edited by the admin'");
        var images = await CountAsync("SELECT count(*) FROM news_images");

        await using var second = CreateApi("Development");
        _ = second.CreateClient();

        Assert.Equal(remaining, await CountAsync("SELECT count(*) FROM news_items"));
        Assert.Equal(edited, await CountAsync("SELECT count(*) FROM news_items WHERE title = 'Edited by the admin'"));
        Assert.Equal(images, await CountAsync("SELECT count(*) FROM news_images"));
    }

    [Fact]
    public async Task A_company_whose_news_were_all_deleted_gets_the_demo_news_again()
    {
        await using (var first = CreateApi("Development"))
        {
            _ = first.CreateClient();
        }

        await ExecuteAsync("DELETE FROM news_items WHERE tenant_id = (SELECT id FROM companies WHERE identifier = 'harbor-analytics')");
        Assert.Equal(0L, await CountAsync(string.Format(NewsPerCompany, "harbor-analytics")));

        await using var second = CreateApi("Development");
        _ = second.CreateClient();

        Assert.Equal(3L, await CountAsync(string.Format(NewsPerCompany, "harbor-analytics")));
    }

    [Fact]
    public async Task A_company_that_already_has_news_of_its_own_gets_no_demo_news()
    {
        await using (var first = CreateApi("Development"))
        {
            _ = first.CreateClient();
        }

        await ExecuteAsync("DELETE FROM news_items WHERE tenant_id = (SELECT id FROM companies WHERE identifier = 'harbor-analytics')");
        await ExecuteAsync(
            "INSERT INTO news_items (id, tenant_id, title, body, created_at, updated_at, version) "
            + "SELECT gen_random_uuid(), id, 'Own news', 'Written by the company', now(), now(), 1 FROM companies WHERE identifier = 'harbor-analytics'");

        await using var second = CreateApi("Development");
        _ = second.CreateClient();

        Assert.Equal(1L, await CountAsync(string.Format(NewsPerCompany, "harbor-analytics")));
        Assert.InRange(await CountAsync(string.Format(NewsPerCompany, "andina-logistica")), 2L, 4L);
    }

    private WebApplicationFactory<Program> CreateApi(string environment, string? platformPassword = null, string? companyPassword = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment)
                .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
                .UseSetting("DemoData:Enabled", "true")
                .UseSetting("Mail:Host", "localhost")
                .UseSetting("Mail:From", "no-reply@corehr.example")
                .UseSetting("Web:BaseUrl", "https://web.example");
            if (platformPassword is not null)
            {
                builder.UseSetting("DemoData:PlatformAdminPassword", platformPassword);
            }

            if (companyPassword is not null)
            {
                builder.UseSetting("DemoData:CompanyPassword", companyPassword);
            }
        });

    private static Task<HttpResponseMessage> LoginAsync(WebApplicationFactory<Program> api, string email, string password) =>
        api.CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest(email, password));

    private static async Task<CurrentAccountResponse> MeAsync(WebApplicationFactory<Program> api, string email, string password)
    {
        var client = api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);

        return (await client.GetFromJsonAsync<CurrentAccountResponse>("/auth/me"))!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private sealed record TokenResponse(string AccessToken);
}

public class DemoDataDisabledTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task Without_enabling_it_nothing_is_created()
    {
        await using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString));
        _ = api.CreateClient();

        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT (SELECT count(*) FROM accounts) + (SELECT count(*) FROM companies)", connection);

        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync())!);
    }
}
