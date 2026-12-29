using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LedgerFlow.Infrastructure.Persistence.EfCore.Migrations
{
    /// <inheritdoc />
    public partial class AddReversalsAndCheckpoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "reversal_of_entry_id",
                table: "journal_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "account_checkpoints",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    as_of_posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    balance_minor = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account_checkpoints", x => x.id);
                    table.ForeignKey(
                        name: "FK_account_checkpoints_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_journal_entries_reversal_of_entry_id",
                table: "journal_entries",
                column: "reversal_of_entry_id",
                unique: true,
                filter: "reversal_of_entry_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_account_checkpoints_account_asof_line",
                table: "account_checkpoints",
                columns: new[] { "account_id", "as_of_posted_at", "last_line_id" },
                descending: new[] { false, true, true });

            migrationBuilder.AddForeignKey(
                name: "FK_journal_entries_journal_entries_reversal_of_entry_id",
                table: "journal_entries",
                column: "reversal_of_entry_id",
                principalTable: "journal_entries",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_journal_entries_journal_entries_reversal_of_entry_id",
                table: "journal_entries");

            migrationBuilder.DropTable(
                name: "account_checkpoints");

            migrationBuilder.DropIndex(
                name: "ix_journal_entries_reversal_of_entry_id",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "reversal_of_entry_id",
                table: "journal_entries");
        }
    }
}
