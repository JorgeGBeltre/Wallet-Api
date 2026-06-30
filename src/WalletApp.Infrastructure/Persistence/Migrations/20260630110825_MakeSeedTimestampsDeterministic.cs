using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WalletApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MakeSeedTimestampsDeterministic : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("59fa0f9d-1fb2-473d-82d3-982d921b764c"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("8c2a5c5c-cf20-4e50-a92c-567f4c0df2a7"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("c2c1a84f-d890-482a-a9cb-b289c02d1847"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("d7b42ff2-c6db-4876-9cd7-8e6d8cb27dfd"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("ee960d70-349f-4318-8a8b-df2a2cc869a2"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("f88a91da-cfdf-4cf3-bf58-47bc6d58cbcf"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001000"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001001"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001002"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001003"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001004"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001005"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001006"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001007"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("3b8d96cb-cb8e-4a6e-8d2a-c21d0118fb32"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5180f9bb-0081-42ab-8e0f-90e6371cb0a8"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "system_settings",
                keyColumn: "id",
                keyValue: new Guid("10d9fa2d-cb50-48e0-82cc-eb02de572f4e"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "system_settings",
                keyColumn: "id",
                keyValue: new Guid("4ab8df2d-eb32-44df-99ab-c2d1b7654312"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "user_roles",
                keyColumn: "id",
                keyValue: new Guid("7ab8df2d-ebdf-4e32-bd92-c21d011862a9"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("c0f8df2d-fbdf-4cfa-bd21-fa3c44df62a5"),
                column: "created_at",
                value: new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("59fa0f9d-1fb2-473d-82d3-982d921b764c"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(8227));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("8c2a5c5c-cf20-4e50-a92c-567f4c0df2a7"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(8232));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("c2c1a84f-d890-482a-a9cb-b289c02d1847"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(8229));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("d7b42ff2-c6db-4876-9cd7-8e6d8cb27dfd"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(7888));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("ee960d70-349f-4318-8a8b-df2a2cc869a2"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(8236));

            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("f88a91da-cfdf-4cf3-bf58-47bc6d58cbcf"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(8230));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001000"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(9090));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001001"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(9785));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001002"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(9797));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001003"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(9807));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001004"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(9813));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001005"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 966, DateTimeKind.Utc).AddTicks(9819));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001006"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 967, DateTimeKind.Utc).AddTicks(895));

            migrationBuilder.UpdateData(
                table: "role_permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001007"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 967, DateTimeKind.Utc).AddTicks(916));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("3b8d96cb-cb8e-4a6e-8d2a-c21d0118fb32"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 965, DateTimeKind.Utc).AddTicks(9863));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5180f9bb-0081-42ab-8e0f-90e6371cb0a8"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 965, DateTimeKind.Utc).AddTicks(9862));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 965, DateTimeKind.Utc).AddTicks(8550));

            migrationBuilder.UpdateData(
                table: "system_settings",
                keyColumn: "id",
                keyValue: new Guid("10d9fa2d-cb50-48e0-82cc-eb02de572f4e"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 967, DateTimeKind.Utc).AddTicks(1590));

            migrationBuilder.UpdateData(
                table: "system_settings",
                keyColumn: "id",
                keyValue: new Guid("4ab8df2d-eb32-44df-99ab-c2d1b7654312"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 967, DateTimeKind.Utc).AddTicks(2226));

            migrationBuilder.UpdateData(
                table: "user_roles",
                keyColumn: "id",
                keyValue: new Guid("7ab8df2d-ebdf-4e32-bd92-c21d011862a9"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 967, DateTimeKind.Utc).AddTicks(6597));

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("c0f8df2d-fbdf-4cfa-bd21-fa3c44df62a5"),
                column: "created_at",
                value: new DateTime(2026, 6, 30, 3, 56, 38, 967, DateTimeKind.Utc).AddTicks(4234));
        }
    }
}
