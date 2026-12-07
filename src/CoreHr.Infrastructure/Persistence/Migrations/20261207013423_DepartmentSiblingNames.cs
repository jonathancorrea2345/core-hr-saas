using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DepartmentSiblingNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Two siblings cannot share a name, whatever the letter case. A root has no parent, and NULLs never
            // collide in a unique index, so the parent is replaced by an all-zero id to protect the roots too.
            // EF Core cannot model an index on expressions, so it is created here and the snapshot does not change.
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ix_departments_sibling_name ON departments " +
                "(tenant_id, COALESCE(parent_id, '00000000-0000-0000-0000-000000000000'::uuid), lower(name));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX ix_departments_sibling_name;");
        }
    }
}
