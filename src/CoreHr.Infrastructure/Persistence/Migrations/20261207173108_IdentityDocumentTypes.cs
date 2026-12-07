using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IdentityDocumentTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "identity_document_types",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_document_types", x => x.id);
                    table.ForeignKey(
                        name: "FK_identity_document_types_companies_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_identity_document_types_tenant_id",
                table: "identity_document_types",
                column: "tenant_id");

            // A company cannot repeat a name, whatever the letter case. EF Core cannot model an index on
            // expressions, so it is created here and the snapshot does not include it.
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ix_identity_document_types_name ON identity_document_types (tenant_id, lower(name));");

            // The companies that already exist start with the same two types as a new one. This runs as the
            // schema owner, which Row-Level Security does not restrict.
            migrationBuilder.Sql(
                """
                INSERT INTO identity_document_types (id, tenant_id, name, created_at)
                SELECT gen_random_uuid(), companies.id, defaults.name, now()
                FROM companies
                JOIN (VALUES
                    ('es', 'Documento nacional de identidad'),
                    ('es', 'Pasaporte'),
                    ('en', 'National ID'),
                    ('en', 'Passport')) AS defaults (language, name)
                    ON defaults.language = lower(companies.default_language);
                """);

            // Without a tenant the setting is empty or missing, so the comparison is null and no row matches.
            migrationBuilder.Sql("ALTER TABLE identity_document_types ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql(
                """
                CREATE POLICY tenant_isolation ON identity_document_types
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);

            // The application role gets data access only; it never owns or alters tables.
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON identity_document_types TO corehr_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "identity_document_types");
        }
    }
}
