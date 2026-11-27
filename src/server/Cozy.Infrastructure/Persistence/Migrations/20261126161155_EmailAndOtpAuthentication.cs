using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmailAndOtpAuthentication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "phone_number",
                table: "users",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32);

            migrationBuilder.AddColumn<string>(
                name: "email",
                table: "users",
                type: "character varying(320)",
                maxLength: 320,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "normalized_email",
                table: "users",
                type: "character varying(320)",
                maxLength: 320,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "password_hash",
                table: "users",
                type: "character varying(1024)",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "otp_challenges",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    phone_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    purpose = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    code_verifier = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    failed_attempts = table.Column<int>(type: "integer", nullable: false),
                    is_delivered = table.Column<bool>(type: "boolean", nullable: false),
                    invalidated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    consumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_otp_challenges", x => x.id);
                    table.CheckConstraint("ck_otp_challenges_attempts", "failed_attempts BETWEEN 0 AND 5");
                    table.CheckConstraint("ck_otp_challenges_purpose", "purpose IN ('login', 'signup')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_users_normalized_email",
                table: "users",
                column: "normalized_email",
                unique: true,
                filter: "normalized_email IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_contact",
                table: "users",
                sql: "(phone_number IS NOT NULL AND length(btrim(phone_number)) > 0) OR (email IS NOT NULL AND length(btrim(email)) > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_email_credentials",
                table: "users",
                sql: "(email IS NULL AND normalized_email IS NULL AND password_hash IS NULL) OR (email IS NOT NULL AND normalized_email IS NOT NULL AND password_hash IS NOT NULL AND length(btrim(normalized_email)) > 0 AND length(btrim(password_hash)) > 0)");

            migrationBuilder.CreateIndex(
                name: "ix_otp_challenges_phone_number_created_at",
                table: "otp_challenges",
                columns: new[] { "phone_number", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM users WHERE phone_number IS NULL) THEN
                        RAISE EXCEPTION 'Cannot remove email authentication while email-only accounts exist.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "otp_challenges");

            migrationBuilder.DropIndex(
                name: "ix_users_normalized_email",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_contact",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_email_credentials",
                table: "users");

            migrationBuilder.DropColumn(
                name: "email",
                table: "users");

            migrationBuilder.DropColumn(
                name: "normalized_email",
                table: "users");

            migrationBuilder.DropColumn(
                name: "password_hash",
                table: "users");

            migrationBuilder.AlterColumn<string>(
                name: "phone_number",
                table: "users",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);
        }
    }
}
