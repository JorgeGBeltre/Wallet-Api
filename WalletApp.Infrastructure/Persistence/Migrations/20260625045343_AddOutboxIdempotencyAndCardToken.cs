using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WalletApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOutboxIdempotencyAndCardToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "encrypted_cvv",
                table: "cards");

            migrationBuilder.AddColumn<string>(
                name: "card_token",
                table: "cards",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "idempotency_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    endpoint = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status_code = table.Column<int>(type: "integer", nullable: false),
                    response_body = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idempotency_records", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    occurred_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    processed_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true),
                    retry_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("59fa0f9d-1fb2-473d-82d3-982d921b764c"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 980, DateTimeKind.Utc).AddTicks(3690));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("8c2a5c5c-cf20-4e50-a92c-567f4c0df2a7"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 980, DateTimeKind.Utc).AddTicks(3825));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("c2c1a84f-d890-482a-a9cb-b289c02d1847"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 980, DateTimeKind.Utc).AddTicks(3706));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("d7b42ff2-c6db-4876-9cd7-8e6d8cb27dfd"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 979, DateTimeKind.Utc).AddTicks(9929));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("ee960d70-349f-4318-8a8b-df2a2cc869a2"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 980, DateTimeKind.Utc).AddTicks(3857));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("f88a91da-cfdf-4cf3-bf58-47bc6d58cbcf"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 980, DateTimeKind.Utc).AddTicks(3712));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001000"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 980, DateTimeKind.Utc).AddTicks(8714));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001001"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 981, DateTimeKind.Utc).AddTicks(1137));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001002"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 981, DateTimeKind.Utc).AddTicks(1210));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001003"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 981, DateTimeKind.Utc).AddTicks(1242));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001004"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 981, DateTimeKind.Utc).AddTicks(1287));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001005"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 981, DateTimeKind.Utc).AddTicks(1322));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001006"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 981, DateTimeKind.Utc).AddTicks(4285));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001007"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 981, DateTimeKind.Utc).AddTicks(4379));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("3b8d96cb-cb8e-4a6e-8d2a-c21d0118fb32"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 978, DateTimeKind.Utc).AddTicks(4102));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5180f9bb-0081-42ab-8e0f-90e6371cb0a8"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 978, DateTimeKind.Utc).AddTicks(4096));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 978, DateTimeKind.Utc).AddTicks(398));

            migrationBuilder.UpdateData(
                table: "system_settings",
                keyColumn: "id",
                keyValue: new Guid("10d9fa2d-cb50-48e0-82cc-eb02de572f4e"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 981, DateTimeKind.Utc).AddTicks(5987));

            migrationBuilder.UpdateData(
                table: "system_settings",
                keyColumn: "id",
                keyValue: new Guid("4ab8df2d-eb32-44df-99ab-c2d1b7654312"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 981, DateTimeKind.Utc).AddTicks(8319));

            migrationBuilder.UpdateData(
                table: "user_roles",
                keyColumn: "id",
                keyValue: new Guid("7ab8df2d-ebdf-4e32-bd92-c21d011862a9"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 982, DateTimeKind.Utc).AddTicks(6314));

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("c0f8df2d-fbdf-4cfa-bd21-fa3c44df62a5"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 4, 53, 41, 982, DateTimeKind.Utc).AddTicks(1669));

            migrationBuilder.CreateIndex(
                name: "uq_cards_card_token",
                table: "cards",
                column: "card_token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_idempotency_records_key",
                table: "idempotency_records",
                column: "key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_processed_on_utc",
                table: "outbox_messages",
                column: "processed_on_utc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "idempotency_records");

            migrationBuilder.DropTable(
                name: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "uq_cards_card_token",
                table: "cards");

            migrationBuilder.DropColumn(
                name: "card_token",
                table: "cards");

            migrationBuilder.AddColumn<string>(
                name: "encrypted_cvv",
                table: "cards",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("59fa0f9d-1fb2-473d-82d3-982d921b764c"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7713));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("8c2a5c5c-cf20-4e50-a92c-567f4c0df2a7"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7719));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("c2c1a84f-d890-482a-a9cb-b289c02d1847"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7715));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("d7b42ff2-c6db-4876-9cd7-8e6d8cb27dfd"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7310));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("ee960d70-349f-4318-8a8b-df2a2cc869a2"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7723));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("f88a91da-cfdf-4cf3-bf58-47bc6d58cbcf"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7717));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001000"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(8700));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001001"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(9487));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001002"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(9503));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001003"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(9510));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001004"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(9525));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001005"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(9532));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001006"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(687));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001007"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(711));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("3b8d96cb-cb8e-4a6e-8d2a-c21d0118fb32"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 135, DateTimeKind.Utc).AddTicks(9830));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5180f9bb-0081-42ab-8e0f-90e6371cb0a8"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 135, DateTimeKind.Utc).AddTicks(9828));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 135, DateTimeKind.Utc).AddTicks(8539));

            migrationBuilder.UpdateData(
                table: "system_settings",
                keyColumn: "id",
                keyValue: new Guid("10d9fa2d-cb50-48e0-82cc-eb02de572f4e"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(2654));

            migrationBuilder.UpdateData(
                table: "system_settings",
                keyColumn: "id",
                keyValue: new Guid("4ab8df2d-eb32-44df-99ab-c2d1b7654312"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(3512));

            migrationBuilder.UpdateData(
                table: "user_roles",
                keyColumn: "id",
                keyValue: new Guid("7ab8df2d-ebdf-4e32-bd92-c21d011862a9"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(8103));

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("c0f8df2d-fbdf-4cfa-bd21-fa3c44df62a5"),
                column: "created_at",
                value: new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(5563));
        }
    }
}
