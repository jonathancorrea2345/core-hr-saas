using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeePhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "employee_photos",
                columns: table => new
                {
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employee_photos", x => x.employee_id);
                    table.CheckConstraint("ck_employee_photos_size", "octet_length(data) BETWEEN 1 AND 512000");
                    table.CheckConstraint("ck_employee_photos_type", "content_type IN ('image/png', 'image/jpeg')");
                    table.ForeignKey(
                        name: "FK_employee_photos_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_employee_photos_tenant_id_employee_id",
                table: "employee_photos",
                columns: new[] { "tenant_id", "employee_id" });

            // Without a tenant the setting is empty or missing, so the comparison is null and no row matches.
            migrationBuilder.Sql("ALTER TABLE employee_photos ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql(
                """
                CREATE POLICY tenant_isolation ON employee_photos
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);

            // Removing the photo is a DELETE; nothing is granted beyond what the photos need.
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON employee_photos TO corehr_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "employee_photos");
        }
    }
}
