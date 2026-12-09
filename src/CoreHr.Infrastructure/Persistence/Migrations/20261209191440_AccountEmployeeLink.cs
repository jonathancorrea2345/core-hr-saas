using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountEmployeeLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_accounts_tenant_id",
                table: "accounts");

            migrationBuilder.AddColumn<Guid>(
                name: "employee_id",
                table: "accounts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_accounts_employee_id",
                table: "accounts",
                column: "employee_id",
                unique: true,
                filter: "employee_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_accounts_tenant_id_employee_id",
                table: "accounts",
                columns: new[] { "tenant_id", "employee_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_accounts_employees_tenant_id_employee_id",
                table: "accounts",
                columns: new[] { "tenant_id", "employee_id" },
                principalTable: "employees",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_accounts_employees_tenant_id_employee_id",
                table: "accounts");

            migrationBuilder.DropIndex(
                name: "ix_accounts_employee_id",
                table: "accounts");

            migrationBuilder.DropIndex(
                name: "IX_accounts_tenant_id_employee_id",
                table: "accounts");

            migrationBuilder.DropColumn(
                name: "employee_id",
                table: "accounts");

            migrationBuilder.CreateIndex(
                name: "IX_accounts_tenant_id",
                table: "accounts",
                column: "tenant_id");
        }
    }
}
