using System.Net;
using CoreHr.Api.IntegrationTests.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CoreHr.Api.IntegrationTests;

public class HealthEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private const string UnreachableDatabase =
        "Host=127.0.0.1;Port=1;Database=corehr;Username=corehr_app;Password=unused;Timeout=2";

    [Fact]
    public async Task Health_succeeds_when_the_database_is_reachable()
    {
        await using var api = CreateApi(database.AppConnectionString);

        var response = await api.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Health_fails_when_the_database_is_unreachable()
    {
        await using var api = CreateApi(UnreachableDatabase);

        var response = await api.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_failed_health_check_keeps_the_cause_for_the_logs()
    {
        await using var api = CreateApi(UnreachableDatabase);

        var report = await api.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync();

        Assert.NotNull(report.Entries["database"].Exception);
    }

    [Fact]
    public async Task The_api_does_not_start_without_a_connection_string()
    {
        await using var api = CreateApi(string.Empty);

        var error = Assert.Throws<InvalidOperationException>(() => api.CreateClient());

        Assert.Contains("ConnectionStrings:CoreHr", error.Message);
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task OpenApi_is_available_only_in_development(string environment, HttpStatusCode expected)
    {
        await using var api = CreateApi(database.AppConnectionString, environment);

        var response = await api.CreateClient().GetAsync("/openapi/v1.json");

        Assert.Equal(expected, response.StatusCode);
    }

    private static WebApplicationFactory<Program> CreateApi(string connectionString, string environment = "Development") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment(environment)
            .UseSetting("ConnectionStrings:CoreHr", connectionString)
            .UseSetting("Mail:Host", "localhost")
            .UseSetting("Mail:From", "no-reply@corehr.example")
            .UseSetting("Web:BaseUrl", "https://web.example"));
}
