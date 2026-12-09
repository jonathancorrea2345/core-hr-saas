using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RehireAnnulGrant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DELETE: reinstating with the day of the termination annuls it, and the termination disappears.
            migrationBuilder.Sql("GRANT DELETE ON employee_terminations TO corehr_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("REVOKE DELETE ON employee_terminations FROM corehr_app;");
        }
    }
}
