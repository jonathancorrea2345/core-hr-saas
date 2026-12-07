using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeManager : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "manager_id",
                table: "employees",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_employees_tenant_id_id",
                table: "employees",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_employees_tenant_id_manager_id",
                table: "employees",
                columns: new[] { "tenant_id", "manager_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_employees_manager_not_self",
                table: "employees",
                sql: "manager_id <> id");

            migrationBuilder.AddForeignKey(
                name: "FK_employees_employees_tenant_id_manager_id",
                table: "employees",
                columns: new[] { "tenant_id", "manager_id" },
                principalTable: "employees",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_employees_employees_tenant_id_manager_id",
                table: "employees");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_employees_tenant_id_id",
                table: "employees");

            migrationBuilder.DropIndex(
                name: "IX_employees_tenant_id_manager_id",
                table: "employees");

            migrationBuilder.DropCheckConstraint(
                name: "ck_employees_manager_not_self",
                table: "employees");

            migrationBuilder.DropColumn(
                name: "manager_id",
                table: "employees");
        }
    }
}
