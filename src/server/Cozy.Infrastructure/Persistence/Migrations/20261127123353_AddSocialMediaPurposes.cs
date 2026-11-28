using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSocialMediaPurposes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "chat_message_id",
                table: "feed_media_assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "private_conversation_id",
                table: "feed_media_assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "purpose",
                table: "feed_media_assets",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_feed_media_assets_chat_message_id_private_conversation_id",
                table: "feed_media_assets",
                columns: new[] { "chat_message_id", "private_conversation_id" });

            migrationBuilder.CreateIndex(
                name: "ix_feed_media_assets_private_conversation_id",
                table: "feed_media_assets",
                column: "private_conversation_id");

            migrationBuilder.Sql("""
                UPDATE feed_media_assets m SET purpose = 2, private_conversation_id = a.conversation_id, chat_message_id = a.message_id
                FROM chat_attachments a WHERE a.media_id = m.id AND m.post_id IS NULL;
                UPDATE feed_media_assets m SET purpose = 1
                WHERE m.purpose = 0 AND m.post_id IS NULL AND EXISTS (SELECT 1 FROM public_profile_photos p WHERE p.media_id = m.id);
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_media_purpose",
                table: "feed_media_assets",
                sql: "(purpose IN (0,1) AND private_conversation_id IS NULL AND chat_message_id IS NULL) OR (purpose = 2 AND private_conversation_id IS NOT NULL AND post_id IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "fk_feed_media_assets_chat_messages_chat_message_id_private_con~",
                table: "feed_media_assets",
                columns: new[] { "chat_message_id", "private_conversation_id" },
                principalTable: "chat_messages",
                principalColumns: new[] { "id", "conversation_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_feed_media_assets_conversations_private_conversation_id",
                table: "feed_media_assets",
                column: "private_conversation_id",
                principalTable: "conversations",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_feed_media_assets_chat_messages_chat_message_id_private_con~",
                table: "feed_media_assets");

            migrationBuilder.DropForeignKey(
                name: "fk_feed_media_assets_conversations_private_conversation_id",
                table: "feed_media_assets");

            migrationBuilder.DropIndex(
                name: "ix_feed_media_assets_chat_message_id_private_conversation_id",
                table: "feed_media_assets");

            migrationBuilder.DropIndex(
                name: "ix_feed_media_assets_private_conversation_id",
                table: "feed_media_assets");

            migrationBuilder.DropCheckConstraint(
                name: "ck_media_purpose",
                table: "feed_media_assets");

            migrationBuilder.DropColumn(
                name: "chat_message_id",
                table: "feed_media_assets");

            migrationBuilder.DropColumn(
                name: "private_conversation_id",
                table: "feed_media_assets");

            migrationBuilder.DropColumn(
                name: "purpose",
                table: "feed_media_assets");
        }
    }
}
