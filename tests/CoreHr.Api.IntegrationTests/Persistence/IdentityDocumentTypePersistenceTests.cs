using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

/// <summary>The database keeps type names unique per company and each company's types apart.</summary>
public class IdentityDocumentTypePersistenceTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_company_cannot_repeat_a_name_even_with_other_letter_case()
    {
        var (company, _) = await CompanyWithTypeAsync();
        await using var context = database.CreateAppContext(company);
        context.Add(IdentityDocumentType.Create(company, "PASSPORT", Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        var violation = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal("ix_identity_document_types_name", violation.ConstraintName);
    }

    [Fact]
    public async Task The_query_filter_isolates_without_row_level_security()
    {
        var (companyA, typeA) = await CompanyWithTypeAsync();
        await CompanyWithTypeAsync();

        // The administrator bypasses Row-Level Security, so only the query filter applies here.
        await using var context = DatabaseFixture.CreateContext(database.AdminConnectionString, companyA);

        Assert.Equal([typeA.Id], await context.IdentityDocumentTypes.Select(type => type.Id).ToListAsync());
    }

    [Fact]
    public async Task Row_level_security_hides_and_protects_another_tenant_types()
    {
        var (companyA, typeA) = await CompanyWithTypeAsync();
        var (companyB, typeB) = await CompanyWithTypeAsync();
        await using var context = database.CreateAppContext(companyA);

        var ids = await context.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM identity_document_types").ToListAsync();
        var updated = await context.Database.ExecuteSqlAsync(
            $"UPDATE identity_document_types SET name = 'Stolen' WHERE id = {typeB.Id}");
        var deleted = await context.Database.ExecuteSqlAsync(
            $"DELETE FROM identity_document_types WHERE id = {typeB.Id}");
        context.Add(IdentityDocumentType.Create(companyB, "Intruder", Now));
        var inserted = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal([typeA.Id], ids);
        Assert.Equal(0, updated);
        Assert.Equal(0, deleted);
        Assert.Equal(
            PostgresErrorCodes.InsufficientPrivilege,
            Assert.IsType<PostgresException>(inserted.InnerException).SqlState);
    }

    [Fact]
    public async Task The_application_role_has_only_data_access()
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM information_schema.role_table_grants "
            + "WHERE table_name = 'identity_document_types' AND grantee = 'corehr_app'",
            connection);

        Assert.Equal("DELETE,INSERT,SELECT,UPDATE", await command.ExecuteScalarAsync() as string);
    }

    private async Task<(Guid CompanyId, IdentityDocumentType Type)> CompanyWithTypeAsync()
    {
        var company = Company.Create($"documents-{Guid.NewGuid():N}", "Company", "UTC", "en", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, type);
        await context.SaveChangesAsync();

        return (company.Id, type);
    }
}
