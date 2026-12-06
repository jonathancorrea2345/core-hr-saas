using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountTenantLookup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Before sign-in no company is known, so Row-Level Security would hide every account. This function
            // runs with the rights of its owner (the schema owner, who is not subject to the policies) and returns
            // only the company id. The search path is fixed so nobody can substitute the objects it uses.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION find_account_tenant(p_normalized_email text) RETURNS uuid
                    LANGUAGE sql STABLE SECURITY DEFINER
                    SET search_path = pg_catalog, public
                AS $$
                    SELECT tenant_id FROM public.accounts WHERE normalized_email = p_normalized_email
                $$;
                """);
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION find_account_tenant(text) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION find_account_tenant(text) TO corehr_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION find_account_tenant(text);");
        }
    }
}
