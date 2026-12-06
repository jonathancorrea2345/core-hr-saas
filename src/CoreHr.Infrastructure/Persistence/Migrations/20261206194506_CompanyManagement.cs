using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompanyManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "must_change_password",
                table: "accounts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "audit_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    field = table.Column<string>(type: "text", nullable: true),
                    old_value = table.Column<string>(type: "text", nullable: true),
                    new_value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_entries", x => x.id);
                    table.ForeignKey(
                        name: "FK_audit_entries_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_audit_entries_companies_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_account_id",
                table: "audit_entries",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_tenant_id_occurred_at",
                table: "audit_entries",
                columns: new[] { "tenant_id", "occurred_at" });

            // Entries are only ever added: the application role can read and insert, never change or delete.
            // A company reads and writes only its own, like every other table with a tenant.
            migrationBuilder.Sql("ALTER TABLE audit_entries ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql(
                """
                CREATE POLICY tenant_isolation ON audit_entries
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);
            migrationBuilder.Sql("GRANT SELECT, INSERT ON audit_entries TO corehr_app;");

            // The Platform Admin acts above the companies but must not read their data. Instead of opening the
            // tables, three functions do exactly what that role needs. Each runs with the rights of its owner (the
            // schema owner, who is not subject to the policies), with a fixed search path, and only the
            // application role can run it.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION list_companies()
                    RETURNS TABLE (id uuid, identifier text, name text, status text, created_at timestamptz)
                    LANGUAGE sql STABLE SECURITY DEFINER
                    SET search_path = pg_catalog, public
                AS $$
                    SELECT c.id, c.identifier, c.name, c.status, c.created_at
                    FROM public.companies c
                    ORDER BY c.created_at, c.identifier
                $$;
                """);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION register_company(
                    p_id uuid, p_identifier text, p_name text, p_time_zone text, p_default_language text, p_created_at timestamptz)
                    RETURNS void
                    LANGUAGE sql SECURITY DEFINER
                    SET search_path = pg_catalog, public
                AS $$
                    INSERT INTO public.companies (id, identifier, name, time_zone, default_language, status, created_at)
                    VALUES (p_id, p_identifier, p_name, p_time_zone, p_default_language, 'Active', p_created_at)
                $$;
                """);

            // Returns 'changed', 'unchanged' or 'not_found'. A change and its audit entry are one statement
            // block, so one never exists without the other.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION set_company_status(p_company_id uuid, p_status text, p_account_id uuid, p_occurred_at timestamptz)
                    RETURNS text
                    LANGUAGE plpgsql SECURITY DEFINER
                    SET search_path = pg_catalog, public
                AS $$
                DECLARE
                    v_old text;
                BEGIN
                    IF p_status NOT IN ('Active', 'Suspended') THEN
                        RAISE EXCEPTION 'Unknown company status: %', p_status USING ERRCODE = 'invalid_parameter_value';
                    END IF;

                    -- Only the Platform Admin changes a status, and the audit entry must name that account.
                    IF NOT EXISTS (
                        SELECT 1 FROM public.accounts
                        WHERE id = p_account_id AND role = 'PlatformAdmin' AND tenant_id IS NULL) THEN
                        RAISE EXCEPTION 'Only a Platform Admin account can change the status of a company.'
                            USING ERRCODE = 'insufficient_privilege';
                    END IF;

                    SELECT status INTO v_old FROM public.companies WHERE id = p_company_id FOR UPDATE;
                    IF NOT FOUND THEN
                        RETURN 'not_found';
                    END IF;
                    IF v_old = p_status THEN
                        RETURN 'unchanged';
                    END IF;

                    UPDATE public.companies SET status = p_status WHERE id = p_company_id;
                    INSERT INTO public.audit_entries (id, tenant_id, account_id, occurred_at, action, field, old_value, new_value)
                    VALUES (
                        uuidv7(), p_company_id, p_account_id, p_occurred_at,
                        CASE p_status WHEN 'Suspended' THEN 'company.suspended' ELSE 'company.reactivated' END,
                        'status', v_old, p_status);

                    RETURN 'changed';
                END
                $$;
                """);

            migrationBuilder.Sql("REVOKE ALL ON FUNCTION list_companies() FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION list_companies() TO corehr_app;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION register_company(uuid, text, text, text, text, timestamptz) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION register_company(uuid, text, text, text, text, timestamptz) TO corehr_app;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION set_company_status(uuid, text, uuid, timestamptz) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION set_company_status(uuid, text, uuid, timestamptz) TO corehr_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The functions go first, in the reverse order of Up, so none is left pointing at a missing table.
            migrationBuilder.Sql("DROP FUNCTION set_company_status(uuid, text, uuid, timestamptz);");
            migrationBuilder.Sql("DROP FUNCTION register_company(uuid, text, text, text, text, timestamptz);");
            migrationBuilder.Sql("DROP FUNCTION list_companies();");

            migrationBuilder.DropTable(
                name: "audit_entries");

            migrationBuilder.DropColumn(
                name: "must_change_password",
                table: "accounts");
        }
    }
}
