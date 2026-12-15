using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261215172624_AddAiFoundation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // pgvector: needs the pgvector/pgvector image (see docker-compose.yml); the chunk tables of the next migration use it.
        migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS vector;");

        migrationBuilder.CreateTable(
            name: "ai_cache",
            columns: table => new
            {
                key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                operation = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                payload = table.Column<string>(type: "jsonb", nullable: false),
                input_tokens = table.Column<int>(type: "integer", nullable: false),
                output_tokens = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ai_cache", x => x.key);
            });

        migrationBuilder.CreateTable(
            name: "ai_dead_letters",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                payload = table.Column<string>(type: "jsonb", nullable: false),
                job_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                last_error = table.Column<string>(type: "text", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                failed_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                retried_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ai_dead_letters", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "ai_usage",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                operation = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                purpose = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                input_tokens = table.Column<int>(type: "integer", nullable: false),
                output_tokens = table.Column<int>(type: "integer", nullable: false),
                cost_usd = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                cache_hit = table.Column<bool>(type: "boolean", nullable: false),
                content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: true),
                latency_ms = table.Column<int>(type: "integer", nullable: false),
                error = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ai_usage", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_ai_dead_letters_job_key",
            table: "ai_dead_letters",
            column: "job_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_ai_dead_letters_status",
            table: "ai_dead_letters",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_ai_usage_at",
            table: "ai_usage",
            column: "at");

        migrationBuilder.CreateIndex(
            name: "ix_ai_usage_purpose_at",
            table: "ai_usage",
            columns: new[] { "purpose", "at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ai_cache");

        migrationBuilder.DropTable(
            name: "ai_dead_letters");

        migrationBuilder.DropTable(
            name: "ai_usage");
    }
}
