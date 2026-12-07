using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeSearchName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "search_name",
                table: "employees",
                type: "text",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "search_name",
                table: "employees");
        }
    }
}
