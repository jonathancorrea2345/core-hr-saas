using CoreHr.Domain.Companies;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

/// <summary>Companies registered before the document types existed receive them with the migration.</summary>
public class IdentityDocumentTypeBackfillTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task Migrating_gives_each_existing_company_its_two_types_in_its_language()
    {
        // Migrations run as the schema owner, which is how they run in Compose.
        var migrator = new NpgsqlConnectionStringBuilder(database.AppConnectionString) { Username = "corehr_migrator" };
        await using var schema = DatabaseFixture.CreateContext(migrator.ConnectionString);
        await schema.GetService<IMigrator>().MigrateAsync("Positions");

        var spanish = await RegisterAsync("es");
        var english = await RegisterAsync("en");

        await schema.Database.MigrateAsync();

        Assert.Equal(["Documento nacional de identidad", "Pasaporte"], await TypeNamesAsync(spanish));
        Assert.Equal(["National ID", "Passport"], await TypeNamesAsync(english));
    }

    private async Task<Guid> RegisterAsync(string language)
    {
        var company = Company.Create($"backfill-{Guid.NewGuid():N}", "Company", "UTC", language, DateTimeOffset.UtcNow);
        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();

        return company.Id;
    }

    private async Task<List<string>> TypeNamesAsync(Guid companyId)
    {
        await using var context = database.CreateAppContext(companyId);

        return await context.IdentityDocumentTypes.OrderBy(type => type.Name).Select(type => type.Name).ToListAsync();
    }
}
