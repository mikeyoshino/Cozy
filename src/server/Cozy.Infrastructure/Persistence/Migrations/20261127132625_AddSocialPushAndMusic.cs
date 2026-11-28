using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSocialPushAndMusic : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_chat_outbox_shape",
                table: "chat_outbox");

            migrationBuilder.AddColumn<string[]>(
                name: "favorite_artists",
                table: "user_profiles",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.CreateTable(
                name: "social_push_devices",
                columns: table => new
                {
                    installation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    secret_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    platform = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    token = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    permission_granted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_push_devices", x => x.installation_id);
                    table.ForeignKey(
                        name: "fk_social_push_devices_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_push_jobs",
                columns: table => new
                {
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    leased_sequence = table.Column<long>(type: "bigint", nullable: true),
                    lease_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    terminal_code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_push_jobs", x => new { x.conversation_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_social_push_jobs_conversations_conversation_id",
                        column: x => x.conversation_id,
                        principalTable: "conversations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_push_jobs_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_chat_outbox_shape",
                table: "chat_outbox",
                sql: "(kind IN (0,3) AND message_id IS NOT NULL AND read_actor_id IS NULL AND target_user_id IS NULL) OR (kind = 1 AND message_id IS NULL AND read_actor_id IS NOT NULL AND target_user_id IS NULL) OR (kind = 2 AND message_id IS NULL AND read_actor_id IS NULL AND target_user_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_social_push_devices_token_hash",
                table: "social_push_devices",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_push_devices_user_id",
                table: "social_push_devices",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_push_jobs_next_attempt_at",
                table: "social_push_jobs",
                column: "next_attempt_at",
                filter: "terminal_code IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_social_push_jobs_user_id",
                table: "social_push_jobs",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "social_push_devices");

            migrationBuilder.DropTable(
                name: "social_push_jobs");

            migrationBuilder.DropCheckConstraint(
                name: "ck_chat_outbox_shape",
                table: "chat_outbox");

            migrationBuilder.DropColumn(
                name: "favorite_artists",
                table: "user_profiles");

            migrationBuilder.AddCheckConstraint(
                name: "ck_chat_outbox_shape",
                table: "chat_outbox",
                sql: "(kind = 0 AND message_id IS NOT NULL AND read_actor_id IS NULL AND target_user_id IS NULL) OR (kind = 1 AND message_id IS NULL AND read_actor_id IS NOT NULL AND target_user_id IS NULL) OR (kind = 2 AND message_id IS NULL AND read_actor_id IS NULL AND target_user_id IS NOT NULL)");
        }
    }
}
