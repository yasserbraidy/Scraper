using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130124236_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "crawls",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                site_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                max_pages = table.Column<int>(type: "integer", nullable: false),
                max_depth = table.Column<int>(type: "integer", nullable: false),
                created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                started_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                limit_reached = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_crawls", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "dead_letter_jobs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                crawl_id = table.Column<Guid>(type: "uuid", nullable: false),
                site_key = table.Column<string>(type: "text", nullable: false),
                url = table.Column<string>(type: "text", nullable: false),
                url_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                depth = table.Column<int>(type: "integer", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                last_error = table.Column<string>(type: "text", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                failed_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                retried_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_dead_letter_jobs", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "pages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                site_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                url = table.Column<string>(type: "text", nullable: false),
                url_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                current_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                current_version_no = table.Column<int>(type: "integer", nullable: false),
                title = table.Column<string>(type: "text", nullable: false),
                content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                e_tag = table.Column<string>(type: "text", nullable: true),
                last_modified_header = table.Column<string>(type: "text", nullable: true),
                first_seen_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                last_seen_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                last_crawl_id = table.Column<Guid>(type: "uuid", nullable: true),
                removed_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_pages", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "raw_pages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                crawl_id = table.Column<Guid>(type: "uuid", nullable: false),
                site_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                url = table.Column<string>(type: "text", nullable: false),
                url_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                page_id = table.Column<Guid>(type: "uuid", nullable: true),
                status_code = table.Column<int>(type: "integer", nullable: false),
                content_type = table.Column<string>(type: "text", nullable: true),
                e_tag = table.Column<string>(type: "text", nullable: true),
                last_modified_header = table.Column<string>(type: "text", nullable: true),
                html = table.Column<string>(type: "text", nullable: false),
                fetched_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                fetch_duration_ms = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_raw_pages", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "users",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                password_hash = table.Column<string>(type: "text", nullable: false),
                role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "crawl_urls",
            columns: table => new
            {
                crawl_id = table.Column<Guid>(type: "uuid", nullable: false),
                url_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                url = table.Column<string>(type: "text", nullable: false),
                depth = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                http_status = table.Column<int>(type: "integer", nullable: true),
                last_error = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_crawl_urls", x => new { x.crawl_id, x.url_hash });
                table.ForeignKey(
                    name: "fk_crawl_urls_crawls_crawl_id",
                    column: x => x.crawl_id,
                    principalTable: "crawls",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "page_versions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                page_id = table.Column<Guid>(type: "uuid", nullable: false),
                version_no = table.Column<int>(type: "integer", nullable: false),
                title = table.Column<string>(type: "text", nullable: false),
                blocks = table.Column<string>(type: "jsonb", nullable: false),
                fields = table.Column<string>(type: "jsonb", nullable: false),
                plain_text = table.Column<string>(type: "text", nullable: false),
                content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                crawl_id = table.Column<Guid>(type: "uuid", nullable: false),
                crawled_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                search_vector = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true, computedColumnSql: "setweight(to_tsvector('english', coalesce(title, '')), 'A') || setweight(to_tsvector('english', coalesce(plain_text, '')), 'B')", stored: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_page_versions", x => x.id);
                table.ForeignKey(
                    name: "fk_page_versions_pages_page_id",
                    column: x => x.page_id,
                    principalTable: "pages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "refresh_tokens",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                revoked_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                replaced_by_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_refresh_tokens", x => x.id);
                table.ForeignKey(
                    name: "fk_refresh_tokens_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "page_links",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                page_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                target_url = table.Column<string>(type: "text", nullable: false),
                target_url_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                text = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_page_links", x => x.id);
                table.ForeignKey(
                    name: "fk_page_links_page_versions_page_version_id",
                    column: x => x.page_version_id,
                    principalTable: "page_versions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_crawl_urls_crawl_id_status",
            table: "crawl_urls",
            columns: new[] { "crawl_id", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_crawls_site_key_status",
            table: "crawls",
            columns: new[] { "site_key", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_crawls_started_at",
            table: "crawls",
            column: "started_at");

        migrationBuilder.CreateIndex(
            name: "ix_dead_letter_jobs_crawl_id_url_hash",
            table: "dead_letter_jobs",
            columns: new[] { "crawl_id", "url_hash" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_dead_letter_jobs_status",
            table: "dead_letter_jobs",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_page_links_page_version_id",
            table: "page_links",
            column: "page_version_id");

        migrationBuilder.CreateIndex(
            name: "ix_page_links_target_url_hash",
            table: "page_links",
            column: "target_url_hash");

        migrationBuilder.CreateIndex(
            name: "ix_page_versions_page_id_version_no",
            table: "page_versions",
            columns: new[] { "page_id", "version_no" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_page_versions_search_vector",
            table: "page_versions",
            column: "search_vector")
            .Annotation("Npgsql:IndexMethod", "GIN");

        migrationBuilder.CreateIndex(
            name: "ix_pages_site_key_status",
            table: "pages",
            columns: new[] { "site_key", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_pages_site_key_url_hash",
            table: "pages",
            columns: new[] { "site_key", "url_hash" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pages_url_hash",
            table: "pages",
            column: "url_hash");

        migrationBuilder.CreateIndex(
            name: "ix_raw_pages_crawl_id_url_hash",
            table: "raw_pages",
            columns: new[] { "crawl_id", "url_hash" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_raw_pages_page_id_fetched_at",
            table: "raw_pages",
            columns: new[] { "page_id", "fetched_at" });

        migrationBuilder.CreateIndex(
            name: "ix_refresh_tokens_token_hash",
            table: "refresh_tokens",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_refresh_tokens_user_id",
            table: "refresh_tokens",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_users_email",
            table: "users",
            column: "email",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "crawl_urls");

        migrationBuilder.DropTable(
            name: "dead_letter_jobs");

        migrationBuilder.DropTable(
            name: "page_links");

        migrationBuilder.DropTable(
            name: "raw_pages");

        migrationBuilder.DropTable(
            name: "refresh_tokens");

        migrationBuilder.DropTable(
            name: "crawls");

        migrationBuilder.DropTable(
            name: "page_versions");

        migrationBuilder.DropTable(
            name: "users");

        migrationBuilder.DropTable(
            name: "pages");
    }
}
