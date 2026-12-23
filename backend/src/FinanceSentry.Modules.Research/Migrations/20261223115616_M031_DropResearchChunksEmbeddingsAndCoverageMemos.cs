using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinanceSentry.Modules.Research.Migrations
{
    /// <inheritdoc />
    public partial class M031_DropResearchChunksEmbeddingsAndCoverageMemos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "coverage_memos",
                schema: "research");

            migrationBuilder.DropTable(
                name: "research_embeddings",
                schema: "research");

            migrationBuilder.DropTable(
                name: "research_chunks",
                schema: "research");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "coverage_memos",
                schema: "research",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    Body = table.Column<string>(type: "text", nullable: false),
                    CostUsd = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    InputTokens = table.Column<int>(type: "integer", nullable: false),
                    JournalEntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ModelId = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    OutputTokens = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Ticker = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Verdict = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_coverage_memos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "research_chunks",
                schema: "research",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    ContentHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    EndOffset = table.Column<int>(type: "integer", nullable: true),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    StartOffset = table.Column<int>(type: "integer", nullable: true),
                    Text = table.Column<string>(type: "text", nullable: false),
                    TokenEstimate = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_research_chunks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_research_chunks_research_documents_DocumentId",
                        column: x => x.DocumentId,
                        principalSchema: "research",
                        principalTable: "research_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "research_embeddings",
                schema: "research",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    ChunkId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    Dimensions = table.Column<int>(type: "integer", nullable: false),
                    EmbeddingVersion = table.Column<int>(type: "integer", nullable: false),
                    Model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Provider = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Vector = table.Column<float[]>(type: "real[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_research_embeddings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_research_embeddings_research_chunks_ChunkId",
                        column: x => x.ChunkId,
                        principalSchema: "research",
                        principalTable: "research_chunks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "idx_coverage_memos_created",
                schema: "research",
                table: "coverage_memos",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "idx_coverage_memos_user_ticker_created",
                schema: "research",
                table: "coverage_memos",
                columns: new[] { "UserId", "Ticker", "CreatedAt" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ux_coverage_memos_entry",
                schema: "research",
                table: "coverage_memos",
                columns: new[] { "UserId", "JournalEntryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_research_chunks_doc_ordinal_hash",
                schema: "research",
                table: "research_chunks",
                columns: new[] { "DocumentId", "Ordinal", "ContentHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_research_embeddings_chunk_provider_model_version",
                schema: "research",
                table: "research_embeddings",
                columns: new[] { "ChunkId", "Provider", "Model", "EmbeddingVersion" },
                unique: true);
        }
    }
}
