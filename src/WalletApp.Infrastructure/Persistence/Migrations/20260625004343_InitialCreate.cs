using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace WalletApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    resource_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    resource_id = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ip_address = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    user_agent = table.Column<string>(type: "text", nullable: true),
                    metadata = table.Column<string>(type: "text", nullable: true),
                    severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "INFO"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_logs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "permissions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_permissions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "roles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "system_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    value = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_system_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    full_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    password_salt = table.Column<byte[]>(type: "bytea", nullable: false),
                    google_id = table.Column<string>(type: "text", nullable: true),
                    kyc_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "PENDING"),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_locked = table.Column<bool>(type: "boolean", nullable: false),
                    failed_login_attempts = table.Column<int>(type: "integer", nullable: false),
                    locked_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_login_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_login_ip = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, defaultValueSql: "NOW()"),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "role_permissions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    permission_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_role_permissions", x => x.id);
                    table.ForeignKey(
                        name: "fk_role_permissions_permissions_permission_id",
                        column: x => x.permission_id,
                        principalTable: "permissions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_role_permissions_roles_role_id",
                        column: x => x.role_id,
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cards",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cardholder_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    last4_digits = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    encrypted_card_number = table.Column<string>(type: "text", nullable: false),
                    encrypted_cvv = table.Column<string>(type: "text", nullable: false),
                    expiration_month = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    expiration_year = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    card_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "VISA"),
                    card_category = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "DEBIT"),
                    billing_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cards", x => x.id);
                    table.ForeignKey(
                        name: "fk_cards_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "otp_codes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code_hash = table.Column<string>(type: "text", nullable: false),
                    purpose = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    max_attempts = table.Column<int>(type: "integer", nullable: false),
                    ip_address = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_otp_codes", x => x.id);
                    table.ForeignKey(
                        name: "fk_otp_codes_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_roles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_roles", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_roles_roles_role_id",
                        column: x => x.role_id,
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_user_roles_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    refresh_token_hash = table.Column<string>(type: "text", nullable: false),
                    device_id = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    device_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ip_address = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_used_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_sessions", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_sessions_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wallets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wallet_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, defaultValue: "Wallet 01"),
                    public_address = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    encrypted_private_key = table.Column<string>(type: "text", nullable: false),
                    key_vault_key_id = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    blockchain_network = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    derivation_path = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wallets", x => x.id);
                    table.ForeignKey(
                        name: "fk_wallets_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "transactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_wallet_id = table.Column<Guid>(type: "uuid", nullable: true),
                    to_address = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(28,18)", precision: 28, scale: 18, nullable: false),
                    fee = table.Column<decimal>(type: "numeric(28,18)", precision: 28, scale: 18, nullable: true),
                    blockchain_tx_hash = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "Pending"),
                    blockchain_network = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    confirmations = table.Column<int>(type: "integer", nullable: false),
                    required_confirmations = table.Column<int>(type: "integer", nullable: false),
                    otp_verified_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    mon_cash_reference = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    mon_cash_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    htg_amount = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: true),
                    exchange_rate = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: true),
                    metadata = table.Column<string>(type: "text", nullable: true),
                    confirmed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transactions", x => x.id);
                    table.ForeignKey(
                        name: "fk_transactions_wallets_from_wallet_id",
                        column: x => x.from_wallet_id,
                        principalTable: "wallets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "id", "created_at", "created_by", "deleted_at", "deleted_by", "description", "is_deleted", "name", "updated_at", "updated_by" },
                values: new object[,]
                {
                    { new Guid("59fa0f9d-1fb2-473d-82d3-982d921b764c"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7713), "System", null, null, "Create/update/delete users", false, "users:write", null, null },
                    { new Guid("8c2a5c5c-cf20-4e50-a92c-567f4c0df2a7"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7719), "System", null, null, "Execute crypto or remittance transactions", false, "transactions:create", null, null },
                    { new Guid("c2c1a84f-d890-482a-a9cb-b289c02d1847"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7715), "System", null, null, "View wallet balance and addresses", false, "wallets:read", null, null },
                    { new Guid("d7b42ff2-c6db-4876-9cd7-8e6d8cb27dfd"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7310), "System", null, null, "View users", false, "users:read", null, null },
                    { new Guid("ee960d70-349f-4318-8a8b-df2a2cc869a2"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7723), "System", null, null, "Manage system settings", false, "system:settings", null, null },
                    { new Guid("f88a91da-cfdf-4cf3-bf58-47bc6d58cbcf"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(7717), "System", null, null, "Generate and configure wallets", false, "wallets:write", null, null }
                });

            migrationBuilder.InsertData(
                table: "roles",
                columns: new[] { "id", "created_at", "created_by", "deleted_at", "deleted_by", "description", "is_deleted", "name", "updated_at", "updated_by" },
                values: new object[,]
                {
                    { new Guid("3b8d96cb-cb8e-4a6e-8d2a-c21d0118fb32"), new DateTime(2026, 6, 25, 0, 43, 40, 135, DateTimeKind.Utc).AddTicks(9830), "System", null, null, "Merchant client receiving payouts", false, "Merchant", null, null },
                    { new Guid("5180f9bb-0081-42ab-8e0f-90e6371cb0a8"), new DateTime(2026, 6, 25, 0, 43, 40, 135, DateTimeKind.Utc).AddTicks(9828), "System", null, null, "Standard end user", false, "User", null, null },
                    { new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"), new DateTime(2026, 6, 25, 0, 43, 40, 135, DateTimeKind.Utc).AddTicks(8539), "System", null, null, "System Administrator with full access", false, "Administrator", null, null }
                });

            migrationBuilder.InsertData(
                table: "system_settings",
                columns: new[] { "id", "created_at", "created_by", "deleted_at", "deleted_by", "description", "is_deleted", "key", "updated_at", "updated_by", "value" },
                values: new object[,]
                {
                    { new Guid("10d9fa2d-cb50-48e0-82cc-eb02de572f4e"), new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(2654), "System", null, null, "Percentage fee applied to remittances.", false, "RemittanceFeePercentage", null, null, "1.5" },
                    { new Guid("4ab8df2d-eb32-44df-99ab-c2d1b7654312"), new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(3512), "System", null, null, "Max failed login attempts before locking account.", false, "MaxFailedLoginAttempts", null, null, "5" }
                });

            migrationBuilder.InsertData(
                table: "users",
                columns: new[] { "id", "created_at", "created_by", "deleted_at", "deleted_by", "email", "failed_login_attempts", "full_name", "google_id", "is_active", "is_deleted", "is_locked", "kyc_status", "last_login_at", "last_login_ip", "locked_until", "password_hash", "password_salt", "phone", "updated_by" },
                values: new object[] { new Guid("c0f8df2d-fbdf-4cfa-bd21-fa3c44df62a5"), new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(5563), "System", null, null, "admin@walletapp.com", 0, "System Administrator", null, true, false, false, "APPROVED", null, null, null, "$argon2id$v=19$m=65536,t=3,p=1$c29tZXNhbHQ$RGF1Y2g4NXBhc3N3b3JkMTIzNDU2Nzg5MA", new byte[] { 10, 11, 12, 13, 14 }, "+18095550000", null });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "id", "created_at", "created_by", "deleted_at", "deleted_by", "is_deleted", "permission_id", "role_id", "updated_at", "updated_by" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001000"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(8700), "System", null, null, false, new Guid("d7b42ff2-c6db-4876-9cd7-8e6d8cb27dfd"), new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"), null, null },
                    { new Guid("00000000-0000-0000-0000-000000001001"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(9487), "System", null, null, false, new Guid("59fa0f9d-1fb2-473d-82d3-982d921b764c"), new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"), null, null },
                    { new Guid("00000000-0000-0000-0000-000000001002"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(9503), "System", null, null, false, new Guid("c2c1a84f-d890-482a-a9cb-b289c02d1847"), new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"), null, null },
                    { new Guid("00000000-0000-0000-0000-000000001003"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(9510), "System", null, null, false, new Guid("f88a91da-cfdf-4cf3-bf58-47bc6d58cbcf"), new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"), null, null },
                    { new Guid("00000000-0000-0000-0000-000000001004"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(9525), "System", null, null, false, new Guid("8c2a5c5c-cf20-4e50-a92c-567f4c0df2a7"), new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"), null, null },
                    { new Guid("00000000-0000-0000-0000-000000001005"), new DateTime(2026, 6, 25, 0, 43, 40, 136, DateTimeKind.Utc).AddTicks(9532), "System", null, null, false, new Guid("ee960d70-349f-4318-8a8b-df2a2cc869a2"), new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"), null, null },
                    { new Guid("00000000-0000-0000-0000-000000001006"), new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(687), "System", null, null, false, new Guid("c2c1a84f-d890-482a-a9cb-b289c02d1847"), new Guid("5180f9bb-0081-42ab-8e0f-90e6371cb0a8"), null, null },
                    { new Guid("00000000-0000-0000-0000-000000001007"), new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(711), "System", null, null, false, new Guid("8c2a5c5c-cf20-4e50-a92c-567f4c0df2a7"), new Guid("5180f9bb-0081-42ab-8e0f-90e6371cb0a8"), null, null }
                });

            migrationBuilder.InsertData(
                table: "user_roles",
                columns: new[] { "id", "created_at", "created_by", "deleted_at", "deleted_by", "is_deleted", "role_id", "updated_at", "updated_by", "user_id" },
                values: new object[] { new Guid("7ab8df2d-ebdf-4e32-bd92-c21d011862a9"), new DateTime(2026, 6, 25, 0, 43, 40, 137, DateTimeKind.Utc).AddTicks(8103), "System", null, null, false, new Guid("65a8df2d-e2d6-4447-9759-994c502b4d1b"), null, null, new Guid("c0f8df2d-fbdf-4cfa-bd21-fa3c44df62a5") });

            migrationBuilder.CreateIndex(
                name: "ix_cards_user_id",
                table: "cards",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_otp_codes_user_id",
                table: "otp_codes",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_role_permissions_permission_id",
                table: "role_permissions",
                column: "permission_id");

            migrationBuilder.CreateIndex(
                name: "ix_role_permissions_role_id",
                table: "role_permissions",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "ix_transactions_from_wallet_id",
                table: "transactions",
                column: "from_wallet_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_roles_role_id",
                table: "user_roles",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_roles_user_id",
                table: "user_roles",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_sessions_user_id",
                table: "user_sessions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "uq_users_email",
                table: "users",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_users_google_id",
                table: "users",
                column: "google_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wallets_user_id",
                table: "wallets",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_logs");

            migrationBuilder.DropTable(
                name: "cards");

            migrationBuilder.DropTable(
                name: "otp_codes");

            migrationBuilder.DropTable(
                name: "role_permissions");

            migrationBuilder.DropTable(
                name: "system_settings");

            migrationBuilder.DropTable(
                name: "transactions");

            migrationBuilder.DropTable(
                name: "user_roles");

            migrationBuilder.DropTable(
                name: "user_sessions");

            migrationBuilder.DropTable(
                name: "permissions");

            migrationBuilder.DropTable(
                name: "wallets");

            migrationBuilder.DropTable(
                name: "roles");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
