using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Positions;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

/// <summary>HR keeps the positions of its company: create, list, rename and delete.</summary>
public sealed class PositionEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            .UseSetting("Web:BaseUrl", "https://web.example")
            .ConfigureTestServices(services => services.AddSingleton<IMailSender>(new CapturingMailSender())));

        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    // ---- Create and list

    [Fact]
    public async Task A_position_is_created_with_a_trimmed_name_and_listed()
    {
        var hr = await HrAsync();

        var response = await hr.PostAsJsonAsync("/positions", new PositionRequest("  Analyst "));
        var created = await response.Content.ReadFromJsonAsync<PositionResponse>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Analyst", created!.Name);
        Assert.Equal([created], await ListAsync(hr));
    }

    [Fact]
    public async Task The_list_is_ordered_by_name_and_only_has_the_company_positions()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, "designer");
        await CreateAsync(hr, "Analyst");
        await CreateAsync(await HrAsync(), "Builder");

        var list = await ListAsync(hr);

        Assert.Equal(["Analyst", "designer"], list.Select(position => position.Name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task A_blank_name_is_rejected_and_nothing_is_created(string? name)
    {
        var hr = await HrAsync();

        var response = await hr.PostAsJsonAsync("/positions", new PositionRequest(name!));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(PositionProblem.InvalidNameTitle, await TitleAsync(response));
        Assert.Empty(await ListAsync(hr));
    }

    [Fact]
    public async Task A_name_of_100_characters_is_accepted_and_one_of_101_is_not()
    {
        var hr = await HrAsync();

        var ok = await hr.PostAsJsonAsync("/positions", new PositionRequest(new string('a', 100)));
        var tooLong = await hr.PostAsJsonAsync("/positions", new PositionRequest(new string('b', 101)));

        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    // ---- Unique name

    [Fact]
    public async Task A_repeated_name_is_a_conflict_even_with_other_letter_case()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, "Analyst");

        var response = await hr.PostAsJsonAsync("/positions", new PositionRequest("ANALYST"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(PositionProblem.DuplicateNameTitle, await TitleAsync(response));
        Assert.Single(await ListAsync(hr));
    }

    [Fact]
    public async Task Another_company_may_use_the_same_name()
    {
        await CreateAsync(await HrAsync(), "Analyst");

        await CreateAsync(await HrAsync(), "Analyst");
    }

    [Fact]
    public async Task Two_creations_of_the_same_name_at_once_leave_one()
    {
        var hr = await HrAsync();

        var results = await Task.WhenAll(
            hr.PostAsJsonAsync("/positions", new PositionRequest("Analyst")),
            hr.PostAsJsonAsync("/positions", new PositionRequest("Analyst")));

        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(await ListAsync(hr));
    }

    // ---- Rename

    [Fact]
    public async Task A_position_is_renamed_and_only_the_letter_case_may_change()
    {
        var hr = await HrAsync();
        var position = await CreateAsync(hr, "analyst");

        var renamed = await hr.PutAsJsonAsync($"/positions/{position.Id}", new PositionRequest(" Designer "));
        var recased = await hr.PutAsJsonAsync($"/positions/{position.Id}", new PositionRequest("DESIGNER"));

        Assert.Equal(HttpStatusCode.NoContent, renamed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, recased.StatusCode);
        Assert.Equal("DESIGNER", Assert.Single(await ListAsync(hr)).Name);
    }

    [Fact]
    public async Task Renaming_to_a_taken_name_is_a_conflict_and_changes_nothing()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, "Analyst");
        var designer = await CreateAsync(hr, "Designer");

        var response = await hr.PutAsJsonAsync($"/positions/{designer.Id}", new PositionRequest("ANALYST"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(PositionProblem.DuplicateNameTitle, await TitleAsync(response));
        Assert.Equal(["Analyst", "Designer"], (await ListAsync(hr)).Select(position => position.Name));
    }

    [Fact]
    public async Task Renaming_to_a_blank_name_is_rejected()
    {
        var hr = await HrAsync();
        var position = await CreateAsync(hr, "Analyst");

        var response = await hr.PutAsJsonAsync($"/positions/{position.Id}", new PositionRequest("  "));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Analyst", Assert.Single(await ListAsync(hr)).Name);
    }

    // ---- Delete

    [Fact]
    public async Task A_position_is_deleted()
    {
        var hr = await HrAsync();
        var position = await CreateAsync(hr, "Analyst");

        var response = await hr.DeleteAsync($"/positions/{position.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await ListAsync(hr));
    }

    [Fact]
    public async Task Two_deletions_at_once_answer_one_success_and_one_not_found()
    {
        var hr = await HrAsync();
        var position = await CreateAsync(hr, "Analyst");

        var results = await Task.WhenAll(
            hr.DeleteAsync($"/positions/{position.Id}"),
            hr.DeleteAsync($"/positions/{position.Id}"));

        Assert.Single(results, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.NotFound);
    }

    // ---- Isolation and access

    [Fact]
    public async Task A_position_of_another_company_and_an_unknown_one_get_the_same_not_found()
    {
        var hr = await HrAsync();
        var foreign = await CreateAsync(await HrAsync(), "Analyst");
        var unknownId = Guid.NewGuid();

        var rename = await hr.PutAsJsonAsync($"/positions/{foreign.Id}", new PositionRequest("X"));
        var renameUnknown = await hr.PutAsJsonAsync($"/positions/{unknownId}", new PositionRequest("X"));
        var delete = await hr.DeleteAsync($"/positions/{foreign.Id}");
        var deleteUnknown = await hr.DeleteAsync($"/positions/{unknownId}");

        Assert.All(new[] { rename, renameUnknown, delete, deleteUnknown }, response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        Assert.Equal(PositionProblem.NotFoundTitle, await TitleAsync(rename));
        Assert.Equal(PositionProblem.NotFoundTitle, await TitleAsync(renameUnknown));
        Assert.Equal(PositionProblem.NotFoundTitle, await TitleAsync(delete));
        Assert.Equal(PositionProblem.NotFoundTitle, await TitleAsync(deleteUnknown));
        Assert.Equal("Analyst", await PositionNameInDatabaseAsync(foreign.Id));
    }

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Only_hr_can_use_the_position_endpoints(AccountRole role)
    {
        var company = await CreateCompanyAsync();
        var hr = await SignedInAsync(AccountRole.Hr, company);
        var position = await CreateAsync(hr, "Analyst");
        var other = await SignedInAsync(role, role == AccountRole.PlatformAdmin ? null : company);

        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/positions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync("/positions", new PositionRequest("X"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsJsonAsync($"/positions/{position.Id}", new PositionRequest("X"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"/positions/{position.Id}")).StatusCode);
        Assert.Equal("Analyst", Assert.Single(await ListAsync(hr)).Name);
    }

    [Fact]
    public async Task Without_a_session_every_position_endpoint_answers_unauthorized()
    {
        var anonymous = _api.CreateClient();
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/positions")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/positions", new PositionRequest("X"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync($"/positions/{id}", new PositionRequest("X"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"/positions/{id}")).StatusCode);
    }

    [Fact]
    public async Task A_control_character_is_rejected_and_another_form_of_an_accent_is_a_duplicate()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, "T\u00e9cnico");

        var control = await hr.PostAsJsonAsync("/positions", new PositionRequest("a\0b"));
        var decomposed = await hr.PostAsJsonAsync("/positions", new PositionRequest("Te\u0301cnico"));

        Assert.Equal(HttpStatusCode.BadRequest, control.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, decomposed.StatusCode);
    }

    // ---- Helpers

    [Fact]
    public async Task Accented_names_are_listed_in_alphabetical_order()
    {
        var client = await HrAsync();
        foreach (var name in new[] { "Zapata", "Álvarez", "Ñúñez", "benítez" })
        {
            await CreateAsync(client, name);
        }

        var listed = await client.GetFromJsonAsync<PositionResponse[]>("/positions");

        Assert.Equal(["Álvarez", "benítez", "Ñúñez", "Zapata"], listed!.Select(item => item.Name));
    }

    private async Task<HttpClient> HrAsync() => await SignedInAsync(AccountRole.Hr, await CreateCompanyAsync());

    private static async Task<PositionResponse> CreateAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/positions", new PositionRequest(name));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<PositionResponse>())!;
    }

    private static async Task<List<PositionResponse>> ListAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<PositionResponse>>("/positions"))!;

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())?.Title;

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"position-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();

        return company;
    }

    private async Task<HttpClient> SignedInAsync(AccountRole role, Company? company)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";

        using (var scope = _api.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company?.Id;
            var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
                .CreateAsync(Account.Create(email, role, company?.Id), Password);
            Assert.True(created.Succeeded);
        }

        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private async Task<string> PositionNameInDatabaseAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT name FROM positions WHERE id = '{id}'", connection);

        return (string)(await command.ExecuteScalarAsync())!;
    }

    private sealed record TokenResponse(string AccessToken);
}
