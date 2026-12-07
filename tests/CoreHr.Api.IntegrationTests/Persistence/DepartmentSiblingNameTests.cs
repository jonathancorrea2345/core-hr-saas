using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

/// <summary>The database refuses two departments with the same name under the same parent.</summary>
public class DepartmentSiblingNameTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Two_siblings_cannot_share_a_name_even_with_other_letter_case()
    {
        var (company, parent) = await CompanyWithParentAsync();
        await SaveAsync(company, Department.Create(company.Id, "Treasury", Now, parent));

        await AssertDuplicateAsync(company, Department.Create(company.Id, "TREASURY", Now, parent));
    }

    [Fact]
    public async Task Two_root_departments_cannot_share_a_name()
    {
        var (company, _) = await CompanyWithParentAsync();

        // "Finance" is already a root of this company.
        await AssertDuplicateAsync(company, Department.Create(company.Id, "finance", Now));
    }

    [Fact]
    public async Task The_same_name_is_accepted_under_a_different_parent()
    {
        var (company, finance) = await CompanyWithParentAsync();
        var sales = Department.Create(company.Id, "Sales", Now);
        await SaveAsync(company, sales);
        await SaveAsync(company, Department.Create(company.Id, "Support", Now, finance));

        await SaveAsync(company, Department.Create(company.Id, "Support", Now, sales));
    }

    [Fact]
    public async Task A_root_and_a_child_may_share_a_name()
    {
        var (company, finance) = await CompanyWithParentAsync();

        await SaveAsync(company, Department.Create(company.Id, "Finance", Now, finance));
    }

    [Fact]
    public async Task Another_company_may_use_the_same_names()
    {
        var (_, _) = await CompanyWithParentAsync();
        var other = Company.Create($"other-{Guid.NewGuid():N}", "Other", "UTC", "en", Now);
        await using (var context = database.CreateAppContext(other.Id))
        {
            context.Add(other);
            await context.SaveChangesAsync();
        }

        await SaveAsync(other, Department.Create(other.Id, "Finance", Now));
    }

    private async Task<(Company Company, Department Finance)> CompanyWithParentAsync()
    {
        var company = Company.Create($"siblings-{Guid.NewGuid():N}", "Company", "UTC", "en", Now);
        var finance = Department.Create(company.Id, "Finance", Now);
        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, finance);
        await context.SaveChangesAsync();

        return (company, finance);
    }

    private async Task SaveAsync(Company company, Department department)
    {
        await using var context = database.CreateAppContext(company.Id);
        context.Add(department);
        await context.SaveChangesAsync();
    }

    private async Task AssertDuplicateAsync(Company company, Department department)
    {
        await using var context = database.CreateAppContext(company.Id);
        context.Add(department);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }
}
