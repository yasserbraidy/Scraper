using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261215175221_AddKnowledgeGraph : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "kg_extraction_log",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                page_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                chunk_id = table.Column<Guid>(type: "uuid", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                error = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_kg_extraction_log", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "kg_node",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_kg_node", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "kg_alias",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                node_id = table.Column<Guid>(type: "uuid", nullable: false),
                alias = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                normalized = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_kg_alias", x => x.id);
                table.ForeignKey(
                    name: "fk_kg_alias_kg_node_node_id",
                    column: x => x.node_id,
                    principalTable: "kg_node",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "kg_edge",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                source_id = table.Column<Guid>(type: "uuid", nullable: false),
                target_id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                properties = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_kg_edge", x => x.id);
                table.ForeignKey(
                    name: "fk_kg_edge_kg_node_source_id",
                    column: x => x.source_id,
                    principalTable: "kg_node",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_kg_edge_kg_node_target_id",
                    column: x => x.target_id,
                    principalTable: "kg_node",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "kg_merge_log",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                node_id = table.Column<Guid>(type: "uuid", nullable: false),
                merged_name = table.Column<string>(type: "text", nullable: false),
                rule = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_kg_merge_log", x => x.id);
                table.ForeignKey(
                    name: "fk_kg_merge_log_kg_node_node_id",
                    column: x => x.node_id,
                    principalTable: "kg_node",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "kg_evidence",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                edge_id = table.Column<Guid>(type: "uuid", nullable: false),
                chunk_id = table.Column<Guid>(type: "uuid", nullable: false),
                page_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                source_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                span = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_kg_evidence", x => x.id);
                table.ForeignKey(
                    name: "fk_kg_evidence_kg_edge_edge_id",
                    column: x => x.edge_id,
                    principalTable: "kg_edge",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_kg_evidence_page_chunks_chunk_id",
                    column: x => x.chunk_id,
                    principalTable: "page_chunks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_kg_alias_node_id_normalized",
            table: "kg_alias",
            columns: new[] { "node_id", "normalized" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_kg_alias_normalized",
            table: "kg_alias",
            column: "normalized");

        migrationBuilder.CreateIndex(
            name: "ix_kg_edge_source_id_target_id_type",
            table: "kg_edge",
            columns: new[] { "source_id", "target_id", "type" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_kg_edge_target_id",
            table: "kg_edge",
            column: "target_id");

        migrationBuilder.CreateIndex(
            name: "ix_kg_evidence_chunk_id",
            table: "kg_evidence",
            column: "chunk_id");

        migrationBuilder.CreateIndex(
            name: "ix_kg_evidence_edge_id",
            table: "kg_evidence",
            column: "edge_id");

        migrationBuilder.CreateIndex(
            name: "ix_kg_evidence_page_version_id",
            table: "kg_evidence",
            column: "page_version_id");

        migrationBuilder.CreateIndex(
            name: "ix_kg_extraction_log_page_version_id",
            table: "kg_extraction_log",
            column: "page_version_id");

        migrationBuilder.CreateIndex(
            name: "ix_kg_merge_log_node_id",
            table: "kg_merge_log",
            column: "node_id");

        migrationBuilder.CreateIndex(
            name: "ix_kg_node_type_key",
            table: "kg_node",
            columns: new[] { "type", "key" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "kg_alias");

        migrationBuilder.DropTable(
            name: "kg_evidence");

        migrationBuilder.DropTable(
            name: "kg_extraction_log");

        migrationBuilder.DropTable(
            name: "kg_merge_log");

        migrationBuilder.DropTable(
            name: "kg_edge");

        migrationBuilder.DropTable(
            name: "kg_node");
    }
}
