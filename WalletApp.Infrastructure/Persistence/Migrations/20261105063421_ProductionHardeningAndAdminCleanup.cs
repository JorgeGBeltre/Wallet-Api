using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WalletApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProductionHardeningAndAdminCleanup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_ledger_entries_users_user_id",
                table: "ledger_entries");

            migrationBuilder.DropIndex(
                name: "ix_user_sessions_user_id",
                table: "user_sessions");

            migrationBuilder.DropIndex(
                name: "ix_otp_codes_user_id",
                table: "otp_codes");

            migrationBuilder.Sql("""
                DELETE FROM user_roles WHERE id = '7ab8df2d-ebdf-4e32-bd92-c21d011862a9';
                DELETE FROM users u
                WHERE u.id = 'c0f8df2d-fbdf-4cfa-bd21-fa3c44df62a5'
                  AND NOT EXISTS (SELECT 1 FROM wallets w WHERE w.user_id = u.id)
                  AND NOT EXISTS (SELECT 1 FROM ledger_entries l WHERE l.user_id = u.id)
                  AND NOT EXISTS (SELECT 1 FROM payments p WHERE p.user_id = u.id);
                """);

            migrationBuilder.CreateIndex(
                name: "ix_user_sessions_user_id_is_active_expires_at",
                table: "user_sessions",
                columns: new[] { "user_id", "is_active", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_transactions_blockchain_tx_hash",
                table: "transactions",
                column: "blockchain_tx_hash");

            migrationBuilder.CreateIndex(
                name: "ix_transactions_status_created_at",
                table: "transactions",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_transactions_to_address",
                table: "transactions",
                column: "to_address");

            migrationBuilder.CreateIndex(
                name: "ix_otp_codes_user_id_purpose_expires_at",
                table: "otp_codes",
                columns: new[] { "user_id", "purpose", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_created_at",
                table: "audit_logs",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_user_id_created_at",
                table: "audit_logs",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.AddForeignKey(
                name: "fk_ledger_entries_users_user_id",
                table: "ledger_entries",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_ledger_entries_users_user_id",
                table: "ledger_entries");

            migrationBuilder.DropIndex(
                name: "ix_user_sessions_user_id_is_active_expires_at",
                table: "user_sessions");

            migrationBuilder.DropIndex(
                name: "ix_transactions_blockchain_tx_hash",
                table: "transactions");

            migrationBuilder.DropIndex(
                name: "ix_transactions_status_created_at",
                table: "transactions");

            migrationBuilder.DropIndex(
                name: "ix_transactions_to_address",
                table: "transactions");

            migrationBuilder.DropIndex(
                name: "ix_otp_codes_user_id_purpose_expires_at",
                table: "otp_codes");

            migrationBuilder.DropIndex(
                name: "ix_audit_logs_created_at",
                table: "audit_logs");

            migrationBuilder.DropIndex(
                name: "ix_audit_logs_user_id_created_at",
                table: "audit_logs");

            migrationBuilder.CreateIndex(
                name: "ix_user_sessions_user_id",
                table: "user_sessions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_otp_codes_user_id",
                table: "otp_codes",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_ledger_entries_users_user_id",
                table: "ledger_entries",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
