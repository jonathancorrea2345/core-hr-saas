using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreHr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompanyNews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "news_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_news_items", x => x.id);
                    table.UniqueConstraint("AK_news_items_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_news_items_companies_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "news_images",
                columns: table => new
                {
                    news_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_news_images", x => x.news_id);
                    table.CheckConstraint("ck_news_images_size", "octet_length(data) BETWEEN 1 AND 1048576");
                    table.CheckConstraint("ck_news_images_type", "content_type IN ('image/png', 'image/jpeg')");
                    table.ForeignKey(
                        name: "FK_news_images_news_items_tenant_id_news_id",
                        columns: x => new { x.tenant_id, x.news_id },
                        principalTable: "news_items",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_news_images_tenant_id_news_id",
                table: "news_images",
                columns: new[] { "tenant_id", "news_id" });

            migrationBuilder.CreateIndex(
                name: "IX_news_items_tenant_id_created_at_id",
                table: "news_items",
                columns: new[] { "tenant_id", "created_at", "id" });

            // Without a tenant the setting is empty or missing, so the comparison is null and no row matches.
            foreach (var table in new[] { "news_items", "news_images" })
            {
                migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql(
                    $"""
                    CREATE POLICY tenant_isolation ON {table}
                        USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                        WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                    """);

                // Deleting the news is a DELETE, and so is taking its image away; nothing is granted beyond the data.
                migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE, DELETE ON {table} TO corehr_app;");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "news_images");

            migrationBuilder.DropTable(
                name: "news_items");
        }
    }
}
