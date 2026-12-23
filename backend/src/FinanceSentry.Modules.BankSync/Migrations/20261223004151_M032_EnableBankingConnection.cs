using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinanceSentry.Modules.BankSync.Migrations
{
    /// <inheritdoc />
    public partial class M032_EnableBankingConnection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EnableBankingConnectionId",
                schema: "bank_sync",
                table: "BankAccounts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EnableBankingConnections",
                schema: "bank_sync",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Reference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "CREATED"),
                    EncryptedSessionId = table.Column<byte[]>(type: "bytea", nullable: false),
                    Iv = table.Column<byte[]>(type: "bytea", nullable: false),
                    AuthTag = table.Column<byte[]>(type: "bytea", nullable: false),
                    KeyVersion = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    ConnectionExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastSyncAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Health_State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "Healthy"),
                    Health_ConsecutiveFailures = table.Column<int>(type: "integer", nullable: false),
                    Health_FirstFailureAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Health_LastFailureAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Health_LastSuccessAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Health_LastFailureClass = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Health_LastFailureCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Health_SuspectSince = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Health_StateChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Health_NotBefore = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnableBankingConnections", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_EnableBankingConnectionId",
                schema: "bank_sync",
                table: "BankAccounts",
                column: "EnableBankingConnectionId");

            migrationBuilder.CreateIndex(
                name: "idx_enablebanking_connection_reference_unique",
                schema: "bank_sync",
                table: "EnableBankingConnections",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_enablebanking_connection_user_id",
                schema: "bank_sync",
                table: "EnableBankingConnections",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "idx_enablebanking_connection_user_provider_unique",
                schema: "bank_sync",
                table: "EnableBankingConnections",
                columns: new[] { "UserId", "ProviderId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_BankAccounts_EnableBankingConnections_EnableBankingConnecti~",
                schema: "bank_sync",
                table: "BankAccounts",
                column: "EnableBankingConnectionId",
                principalSchema: "bank_sync",
                principalTable: "EnableBankingConnections",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BankAccounts_EnableBankingConnections_EnableBankingConnecti~",
                schema: "bank_sync",
                table: "BankAccounts");

            migrationBuilder.DropTable(
                name: "EnableBankingConnections",
                schema: "bank_sync");

            migrationBuilder.DropIndex(
                name: "IX_BankAccounts_EnableBankingConnectionId",
                schema: "bank_sync",
                table: "BankAccounts");

            migrationBuilder.DropColumn(
                name: "EnableBankingConnectionId",
                schema: "bank_sync",
                table: "BankAccounts");
        }
    }
}
