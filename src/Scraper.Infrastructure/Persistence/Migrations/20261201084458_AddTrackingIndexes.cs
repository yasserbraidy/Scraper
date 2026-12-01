using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261201084458_AddTrackingIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ix_page_versions_crawled_at",
            table: "page_versions",
            column: "crawled_at");

        migrationBuilder.CreateIndex(
            name: "ix_crawl_urls_updated_at",
            table: "crawl_urls",
            column: "updated_at");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_page_versions_crawled_at",
            table: "page_versions");

        migrationBuilder.DropIndex(
            name: "ix_crawl_urls_updated_at",
            table: "crawl_urls");
    }
}
