using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmploymentHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "employee_assignments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_name = table.Column<string>(type: "text", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_path = table.Column<string>(type: "text", nullable: false),
                    manager_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employee_assignments", x => x.id);
                    table.CheckConstraint("ck_employee_assignments_manager_not_self", "manager_id <> employee_id");
                    table.ForeignKey(
                        name: "FK_employee_assignments_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employee_assignments_employees_tenant_id_manager_id",
                        columns: x => new { x.tenant_id, x.manager_id },
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_employee_assignments_day",
                table: "employee_assignments",
                columns: new[] { "tenant_id", "employee_id", "effective_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_employee_assignments_tenant_id_manager_id",
                table: "employee_assignments",
                columns: new[] { "tenant_id", "manager_id" });

            // Every employee registered so far starts its history with what it has today. Runs as the schema owner,
            // which Row-Level Security does not restrict.
            migrationBuilder.Sql(
                """
                WITH RECURSIVE paths AS (
                    SELECT id, tenant_id, name AS path FROM departments WHERE parent_id IS NULL
                    UNION ALL
                    SELECT d.id, d.tenant_id, p.path || ' / ' || d.name
                    FROM departments d JOIN paths p ON p.id = d.parent_id AND p.tenant_id = d.tenant_id
                )
                INSERT INTO employee_assignments
                    (id, tenant_id, employee_id, effective_from, position_id, position_name, department_id, department_path, manager_id)
                SELECT gen_random_uuid(), e.tenant_id, e.id, e.hire_date, e.position_id, r.name, e.department_id, p.path, e.manager_id
                FROM employees e
                JOIN positions r ON r.id = e.position_id AND r.tenant_id = e.tenant_id
                JOIN paths p ON p.id = e.department_id AND p.tenant_id = e.tenant_id;
                """);

            // Without a tenant the setting is empty or missing, so the comparison is null and no row matches.
            migrationBuilder.Sql("ALTER TABLE employee_assignments ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql(
                """
                CREATE POLICY tenant_isolation ON employee_assignments
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);

            // DELETE: a correction that leaves the last entry like the one before removes it.
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON employee_assignments TO corehr_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "employee_assignments");
        }
    }
}
