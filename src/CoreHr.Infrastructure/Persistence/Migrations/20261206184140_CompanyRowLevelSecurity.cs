using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompanyRowLevelSecurity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A company is its own tenant: it sees and writes only the row whose id is the current tenant.
            // Without a tenant the setting is empty or missing, so the comparison is null and no row matches.
            migrationBuilder.Sql("ALTER TABLE companies ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql(
                """
                CREATE POLICY tenant_isolation ON companies
                    USING (id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP POLICY tenant_isolation ON companies;");
            migrationBuilder.Sql("ALTER TABLE companies DISABLE ROW LEVEL SECURITY;");
        }
    }
}
