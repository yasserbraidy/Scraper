using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261215181038_AddKgNodeEmbedding : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Vector>(
            name: "embedding",
            table: "kg_node",
            type: "vector(1536)",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_kg_node_embedding",
            table: "kg_node",
            column: "embedding")
            .Annotation("Npgsql:IndexMethod", "hnsw")
            .Annotation("Npgsql:IndexOperators", new[] { "vector_cosine_ops" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_kg_node_embedding",
            table: "kg_node");

        migrationBuilder.DropColumn(
            name: "embedding",
            table: "kg_node");
    }
}
