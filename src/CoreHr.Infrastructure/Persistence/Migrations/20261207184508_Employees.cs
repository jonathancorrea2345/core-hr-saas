using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Employees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_positions_tenant_id",
                table: "positions");

            migrationBuilder.DropIndex(
                name: "IX_identity_document_types_tenant_id",
                table: "identity_document_types");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_positions_tenant_id_id",
                table: "positions",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_identity_document_types_tenant_id_id",
                table: "identity_document_types",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateTable(
                name: "employees",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    first_name = table.Column<string>(type: "text", nullable: false),
                    last_name = table.Column<string>(type: "text", nullable: false),
                    search_name = table.Column<string>(type: "text", nullable: false),
                    document_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_number = table.Column<string>(type: "text", nullable: false),
                    work_email = table.Column<string>(type: "text", nullable: false),
                    hire_date = table.Column<DateOnly>(type: "date", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    phone = table.Column<string>(type: "text", nullable: true),
                    personal_email = table.Column<string>(type: "text", nullable: true),
                    address = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employees", x => x.id);
                    table.ForeignKey(
                        name: "FK_employees_companies_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employees_departments_tenant_id_department_id",
                        columns: x => new { x.tenant_id, x.department_id },
                        principalTable: "departments",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employees_identity_document_types_tenant_id_document_type_id",
                        columns: x => new { x.tenant_id, x.document_type_id },
                        principalTable: "identity_document_types",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employees_positions_tenant_id_position_id",
                        columns: x => new { x.tenant_id, x.position_id },
                        principalTable: "positions",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_employees_tenant_id_department_id",
                table: "employees",
                columns: new[] { "tenant_id", "department_id" });

            migrationBuilder.CreateIndex(
                name: "IX_employees_tenant_id_document_type_id",
                table: "employees",
                columns: new[] { "tenant_id", "document_type_id" });

            migrationBuilder.CreateIndex(
                name: "IX_employees_tenant_id_position_id",
                table: "employees",
                columns: new[] { "tenant_id", "position_id" });

            // A company cannot repeat a document or a work email, whatever the letter case. EF Core cannot model
            // indexes on expressions, so they are created here and the snapshot does not include them.
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ix_employees_document ON employees (tenant_id, document_type_id, lower(document_number));");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ix_employees_work_email ON employees (tenant_id, lower(work_email));");

            // Without a tenant the setting is empty or missing, so the comparison is null and no row matches.
            migrationBuilder.Sql("ALTER TABLE employees ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql(
                """
                CREATE POLICY tenant_isolation ON employees
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);

            // No DELETE: an employee is never removed by the application.
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE ON employees TO corehr_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "employees");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_positions_tenant_id_id",
                table: "positions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_identity_document_types_tenant_id_id",
                table: "identity_document_types");

            migrationBuilder.CreateIndex(
                name: "IX_positions_tenant_id",
                table: "positions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_identity_document_types_tenant_id",
                table: "identity_document_types",
                column: "tenant_id");
        }
    }
}
