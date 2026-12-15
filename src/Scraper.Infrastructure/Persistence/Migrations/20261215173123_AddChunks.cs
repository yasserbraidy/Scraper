using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;
using Pgvector;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261215173123_AddChunks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:vector", ",,");

        migrationBuilder.CreateTable(
            name: "page_chunks",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                page_id = table.Column<Guid>(type: "uuid", nullable: false),
                page_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                version_no = table.Column<int>(type: "integer", nullable: false),
                chunk_index = table.Column<int>(type: "integer", nullable: false),
                site_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                source_url = table.Column<string>(type: "text", nullable: false),
                heading_path = table.Column<string>(type: "text", nullable: false),
                text = table.Column<string>(type: "text", nullable: false),
                token_count = table.Column<int>(type: "integer", nullable: false),
                content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                chunk_setting = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                is_current = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                search_vector = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true, computedColumnSql: "setweight(to_tsvector('english', coalesce(heading_path, '')), 'A') || setweight(to_tsvector('english', coalesce(text, '')), 'B')", stored: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_page_chunks", x => x.id);
                table.ForeignKey(
                    name: "fk_page_chunks_page_versions_page_version_id",
                    column: x => x.page_version_id,
                    principalTable: "page_versions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_page_chunks_pages_page_id",
                    column: x => x.page_id,
                    principalTable: "pages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "chunk_embeddings",
            columns: table => new
            {
                chunk_id = table.Column<Guid>(type: "uuid", nullable: false),
                model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                vector = table.Column<Vector>(type: "vector(1536)", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chunk_embeddings", x => x.chunk_id);
                table.ForeignKey(
                    name: "fk_chunk_embeddings_page_chunks_chunk_id",
                    column: x => x.chunk_id,
                    principalTable: "page_chunks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_chunk_embeddings_vector",
            table: "chunk_embeddings",
            column: "vector")
            .Annotation("Npgsql:IndexMethod", "hnsw")
            .Annotation("Npgsql:IndexOperators", new[] { "vector_cosine_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_page_chunks_content_hash",
            table: "page_chunks",
            column: "content_hash");

        migrationBuilder.CreateIndex(
            name: "ix_page_chunks_page_id",
            table: "page_chunks",
            column: "page_id");

        migrationBuilder.CreateIndex(
            name: "ix_page_chunks_page_version_id_chunk_setting_chunk_index",
            table: "page_chunks",
            columns: new[] { "page_version_id", "chunk_setting", "chunk_index" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_page_chunks_search_vector",
            table: "page_chunks",
            column: "search_vector")
            .Annotation("Npgsql:IndexMethod", "GIN");

        migrationBuilder.CreateIndex(
            name: "ix_page_chunks_site_key_is_current",
            table: "page_chunks",
            columns: new[] { "site_key", "is_current" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "chunk_embeddings");

        migrationBuilder.DropTable(
            name: "page_chunks");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:vector", ",,");
    }
}
