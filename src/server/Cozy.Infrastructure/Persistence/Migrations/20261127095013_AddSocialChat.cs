using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSocialChat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "conversations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    direct_low_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    direct_high_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    consent = table.Column<int>(type: "integer", nullable: false),
                    initiator_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_sequence = table.Column<long>(type: "bigint", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversations", x => x.id);
                    table.CheckConstraint("ck_conversations_consent", "(kind = 1) OR (consent = 0 AND initiator_id IS NULL) OR (consent IN (1, 2) AND initiator_id IS NOT NULL AND (initiator_id = direct_low_user_id OR initiator_id = direct_high_user_id))");
                    table.CheckConstraint("ck_conversations_sequences", "last_sequence >= 0 AND version >= 0");
                    table.CheckConstraint("ck_conversations_shape", "(kind = 0 AND direct_low_user_id IS NOT NULL AND direct_high_user_id IS NOT NULL AND direct_low_user_id < direct_high_user_id AND party_id IS NULL) OR (kind = 1 AND direct_low_user_id IS NULL AND direct_high_user_id IS NULL AND initiator_id IS NULL AND party_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_conversations_users_direct_high_user_id",
                        column: x => x.direct_high_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conversations_users_direct_low_user_id",
                        column: x => x.direct_low_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conversations_users_initiator_id",
                        column: x => x.initiator_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_write_quotas",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    bucket_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    count = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_write_quotas", x => new { x.user_id, x.operation, x.bucket_start });
                    table.CheckConstraint("ck_social_write_quotas_count", "count > 0");
                    table.CheckConstraint("ck_social_write_quotas_operation", "operation IN ('Send', 'Intro', 'Upload')");
                    table.ForeignKey(
                        name: "fk_social_write_quotas_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "conversation_members",
                columns: table => new
                {
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    read_sequence = table.Column<long>(type: "bigint", nullable: false),
                    joined_at_sequence = table.Column<long>(type: "bigint", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    generation = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversation_members", x => new { x.conversation_id, x.user_id });
                    table.CheckConstraint("ck_conversation_members_sequences", "joined_at_sequence >= 0 AND read_sequence >= joined_at_sequence AND generation > 0");
                    table.ForeignKey(
                        name: "fk_conversation_members_conversations_conversation_id",
                        column: x => x.conversation_id,
                        principalTable: "conversations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_conversation_members_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "conversation_receipt_leases",
                columns: table => new
                {
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lease_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    next_allowed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversation_receipt_leases", x => x.conversation_id);
                    table.CheckConstraint("ck_conversation_receipt_leases_shape", "(lease_id IS NULL) = (lease_until IS NULL)");
                    table.ForeignKey(
                        name: "fk_conversation_receipt_leases_conversations_conversation_id",
                        column: x => x.conversation_id,
                        principalTable: "conversations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "chat_attachments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    media_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_attachments", x => x.id);
                    table.UniqueConstraint("ak_chat_attachments_id_conversation_id", x => new { x.id, x.conversation_id });
                    table.CheckConstraint("ck_chat_attachments_state", "state IN (0, 1, 2, 3)");
                    table.ForeignKey(
                        name: "fk_chat_attachments_conversations_conversation_id",
                        column: x => x.conversation_id,
                        principalTable: "conversations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chat_attachments_feed_media_assets_media_id",
                        column: x => x.media_id,
                        principalTable: "feed_media_assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chat_attachments_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "chat_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sender_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    attachment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payload_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_messages", x => x.id);
                    table.UniqueConstraint("ak_chat_messages_id_conversation_id", x => new { x.id, x.conversation_id });
                    table.CheckConstraint("ck_chat_messages_hash", "payload_hash ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_chat_messages_payload", "(text IS NOT NULL AND length(btrim(text)) > 0 OR attachment_id IS NOT NULL) AND (text IS NULL OR length(text) <= 4000) AND client_message_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_chat_messages_sequence", "sequence > 0");
                    table.ForeignKey(
                        name: "fk_chat_messages_chat_attachments_attachment_id_conversation_id",
                        columns: x => new { x.attachment_id, x.conversation_id },
                        principalTable: "chat_attachments",
                        principalColumns: new[] { "id", "conversation_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chat_messages_conversations_conversation_id",
                        column: x => x.conversation_id,
                        principalTable: "conversations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chat_messages_users_sender_id",
                        column: x => x.sender_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "chat_outbox",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    read_actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    trace_parent = table.Column<string>(type: "character varying(55)", maxLength: 55, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lease_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recipient_cursor = table.Column<Guid>(type: "uuid", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    terminal_code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_outbox", x => x.id);
                    table.CheckConstraint("ck_chat_outbox_progress", "sequence >= 0 AND attempts >= 0 AND ((lease_id IS NULL) = (lease_until IS NULL))");
                    table.CheckConstraint("ck_chat_outbox_shape", "(kind = 0 AND message_id IS NOT NULL AND read_actor_id IS NULL AND target_user_id IS NULL) OR (kind = 1 AND message_id IS NULL AND read_actor_id IS NOT NULL AND target_user_id IS NULL) OR (kind = 2 AND message_id IS NULL AND read_actor_id IS NULL AND target_user_id IS NOT NULL)");
                    table.CheckConstraint("ck_chat_outbox_trace", "trace_parent IS NULL OR (trace_parent ~ '^00-[0-9a-f]{32}-[0-9a-f]{16}-0[0-3]$' AND substring(trace_parent from 4 for 32) <> repeat('0',32) AND substring(trace_parent from 37 for 16) <> repeat('0',16))");
                    table.ForeignKey(
                        name: "fk_chat_outbox_chat_messages_message_id_conversation_id",
                        columns: x => new { x.message_id, x.conversation_id },
                        principalTable: "chat_messages",
                        principalColumns: new[] { "id", "conversation_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chat_outbox_conversations_conversation_id",
                        column: x => x.conversation_id,
                        principalTable: "conversations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chat_outbox_users_read_actor_id",
                        column: x => x.read_actor_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chat_outbox_users_target_user_id",
                        column: x => x.target_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_chat_attachments_conversation_id",
                table: "chat_attachments",
                column: "conversation_id");

            migrationBuilder.CreateIndex(
                name: "ix_chat_attachments_media_id",
                table: "chat_attachments",
                column: "media_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chat_attachments_message_id",
                table: "chat_attachments",
                column: "message_id",
                unique: true,
                filter: "message_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_chat_attachments_message_id_conversation_id",
                table: "chat_attachments",
                columns: new[] { "message_id", "conversation_id" });

            migrationBuilder.CreateIndex(
                name: "ix_chat_attachments_owner_id",
                table: "chat_attachments",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_chat_messages_attachment_id_conversation_id",
                table: "chat_messages",
                columns: new[] { "attachment_id", "conversation_id" });

            migrationBuilder.CreateIndex(
                name: "ix_chat_messages_conversation_id_sequence",
                table: "chat_messages",
                columns: new[] { "conversation_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chat_messages_sender_id_client_message_id",
                table: "chat_messages",
                columns: new[] { "sender_id", "client_message_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chat_outbox_conversation_id_read_actor_id_sequence",
                table: "chat_outbox",
                columns: new[] { "conversation_id", "read_actor_id", "sequence" },
                unique: true,
                filter: "kind = 1");

            migrationBuilder.CreateIndex(
                name: "ix_chat_outbox_message_id",
                table: "chat_outbox",
                column: "message_id",
                unique: true,
                filter: "kind = 0");

            migrationBuilder.CreateIndex(
                name: "ix_chat_outbox_message_id_conversation_id",
                table: "chat_outbox",
                columns: new[] { "message_id", "conversation_id" });

            migrationBuilder.CreateIndex(
                name: "ix_chat_outbox_next_attempt_at_created_at_id",
                table: "chat_outbox",
                columns: new[] { "next_attempt_at", "created_at", "id" },
                filter: "published_at IS NULL AND terminal_code IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_chat_outbox_read_actor_id",
                table: "chat_outbox",
                column: "read_actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_chat_outbox_target_user_id",
                table: "chat_outbox",
                column: "target_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_conversation_members_conversation_id_active_user_id",
                table: "conversation_members",
                columns: new[] { "conversation_id", "active", "user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_conversation_members_user_id_active_conversation_id",
                table: "conversation_members",
                columns: new[] { "user_id", "active", "conversation_id" });

            migrationBuilder.CreateIndex(
                name: "ix_conversations_direct_high_user_id",
                table: "conversations",
                column: "direct_high_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_conversations_direct_low_user_id_direct_high_user_id",
                table: "conversations",
                columns: new[] { "direct_low_user_id", "direct_high_user_id" },
                unique: true,
                filter: "kind = 0");

            migrationBuilder.CreateIndex(
                name: "ix_conversations_initiator_id",
                table: "conversations",
                column: "initiator_id");

            migrationBuilder.CreateIndex(
                name: "ix_conversations_party_id",
                table: "conversations",
                column: "party_id",
                unique: true,
                filter: "kind = 1");

            migrationBuilder.CreateIndex(
                name: "ix_social_write_quotas_bucket_start",
                table: "social_write_quotas",
                column: "bucket_start");

            migrationBuilder.AddForeignKey(
                name: "fk_chat_attachments_chat_messages_message_id_conversation_id",
                table: "chat_attachments",
                columns: new[] { "message_id", "conversation_id" },
                principalTable: "chat_messages",
                principalColumns: new[] { "id", "conversation_id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_chat_attachments_chat_messages_message_id_conversation_id",
                table: "chat_attachments");

            migrationBuilder.DropTable(
                name: "chat_outbox");

            migrationBuilder.DropTable(
                name: "conversation_members");

            migrationBuilder.DropTable(
                name: "conversation_receipt_leases");

            migrationBuilder.DropTable(
                name: "social_write_quotas");

            migrationBuilder.DropTable(
                name: "chat_messages");

            migrationBuilder.DropTable(
                name: "chat_attachments");

            migrationBuilder.DropTable(
                name: "conversations");
        }
    }
}
