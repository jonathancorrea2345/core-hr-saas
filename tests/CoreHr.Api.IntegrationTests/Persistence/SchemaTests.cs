using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

public class SchemaTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("companies", "created_at,default_language,id,identifier,name,status,time_zone")]
    [InlineData("departments", "created_at,id,name,parent_id,tenant_id")]
    [InlineData("positions", "created_at,id,name,tenant_id")]
    [InlineData("identity_document_types", "created_at,id,name,tenant_id")]
    [InlineData("employees", "address,anonymized_at,created_at,department_id,document_number,document_type_id,first_name,hire_date,id,last_name,manager_id,personal_email,phone,position_id,search_name,tenant_id,terminated_on,version,work_email")]
    [InlineData("employee_terminations", "employee_id,id,reason,rehired_on,tenant_id,terminated_on")]
    [InlineData("employee_photos", "content_type,data,employee_id,tenant_id,updated_at")]
    [InlineData("news_items", "body,created_at,id,tenant_id,title,updated_at,version")]
    [InlineData("news_images", "content_type,data,news_id,tenant_id,updated_at")]
    [InlineData("employee_assignments", "department_id,department_path,effective_from,employee_id,id,manager_id,position_id,position_name,tenant_id")]
    public async Task Tables_have_the_specified_columns(string table, string columns)
    {
        var actual = await ScalarAsync<string>(
            database.AdminConnectionString,
            $"SELECT string_agg(column_name, ',' ORDER BY column_name) FROM information_schema.columns WHERE table_name = '{table}'");

        Assert.Equal(columns, actual);
    }

    [Fact]
    public async Task The_application_role_stores_and_reads_companies_and_departments()
    {
        var company = NewCompany("round-trip");
        var parent = Department.Create(company.Id, "Finance", Now);
        var child = Department.Create(company.Id, "Treasury", Now, parent);

        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(company, parent, child);
            await context.SaveChangesAsync();
        }

        await using var reader = database.CreateAppContext(company.Id);
        var storedCompany = await reader.Companies.SingleAsync(c => c.Id == company.Id);
        var storedChild = await reader.Departments.SingleAsync(d => d.Id == child.Id);

        Assert.Equal(CompanyStatus.Active, storedCompany.Status);
        Assert.Equal(Now, storedCompany.CreatedAt);
        Assert.Equal(parent.Id, storedChild.ParentId);
    }

    [Fact]
    public async Task A_company_identifier_is_unique()
    {
        var first = NewCompany("duplicated");
        var second = NewCompany("duplicated");
        await SaveCompanyAsync(first);

        await using var context = database.CreateAppContext(second.Id);
        context.Add(second);

        await AssertViolationAsync(context, PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task A_department_requires_an_existing_company()
    {
        var missingCompanyId = Guid.NewGuid();
        await using var context = database.CreateAppContext(missingCompanyId);
        context.Add(Department.Create(missingCompanyId, "Orphan", Now));

        await AssertViolationAsync(context, PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task The_database_rejects_a_parent_from_another_tenant()
    {
        var first = NewCompany("tenant-first");
        var second = NewCompany("tenant-second");
        var foreignParent = Department.Create(first.Id, "Finance", Now);
        var department = Department.Create(second.Id, "Treasury", Now);

        await SaveCompanyAsync(second);
        await using (var owner = database.CreateAppContext(first.Id))
        {
            owner.AddRange(first, foreignParent);
            await owner.SaveChangesAsync();
        }

        await using var context = database.CreateAppContext(second.Id);
        context.Add(department);
        await context.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlAsync(
                $"UPDATE departments SET parent_id = {foreignParent.Id} WHERE id = {department.Id}"));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
    }

    [Fact]
    public async Task The_application_role_is_restricted()
    {
        var privileged = await ScalarAsync<bool>(
            database.AdminConnectionString,
            "SELECT rolsuper OR rolbypassrls OR rolcreatedb OR rolcreaterole FROM pg_roles WHERE rolname = 'corehr_app'");
        var ownedTables = await ScalarAsync<long>(
            database.AdminConnectionString,
            "SELECT count(*) FROM pg_tables WHERE tableowner = 'corehr_app'");
        var memberships = await ScalarAsync<long>(
            database.AdminConnectionString,
            "SELECT count(*) FROM pg_auth_members WHERE member = 'corehr_app'::regrole");

        Assert.False(privileged);
        Assert.Equal(0, ownedTables);
        Assert.Equal(0, memberships);
    }

    [Theory]
    [InlineData("CREATE TABLE forbidden (id int)")]
    [InlineData("ALTER TABLE departments DISABLE ROW LEVEL SECURITY")]
    [InlineData("SELECT * FROM \"__EFMigrationsHistory\"")]
    [InlineData("DELETE FROM companies")]
    public async Task The_application_role_cannot_change_the_schema_or_read_migrations(string sql)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => ScalarAsync<object>(database.AppConnectionString, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    [Fact]
    public async Task Migrations_are_up_to_date_with_the_model()
    {
        await using var context = database.CreateAppContext();

        Assert.False(context.Database.HasPendingModelChanges());
    }

    private async Task SaveCompanyAsync(Company company)
    {
        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();
    }

    private static Company NewCompany(string identifier) =>
        Company.Create(identifier, "Test company", "UTC", "en", Now);

    private static async Task AssertViolationAsync(DbContext context, string sqlState)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(sqlState, Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    private static async Task<T> ScalarAsync<T>(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }
}
