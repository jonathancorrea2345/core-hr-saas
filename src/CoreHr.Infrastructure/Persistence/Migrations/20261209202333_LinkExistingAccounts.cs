using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Ties the accounts that existed before the link to the employee that has their email as work email, the same rule
    /// that invitations and the creation of employees follow. An account that matches nobody stays unlinked.
    /// </summary>
    public partial class LinkExistingAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE accounts
                SET employee_id = employees.id
                FROM employees
                WHERE accounts.employee_id IS NULL
                  AND accounts.tenant_id = employees.tenant_id
                  AND upper(employees.work_email) = accounts.normalized_email
                  AND NOT EXISTS (SELECT 1 FROM accounts other WHERE other.employee_id = employees.id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The links made here cannot be told from the ones made later, so none is undone.
        }
    }
}
