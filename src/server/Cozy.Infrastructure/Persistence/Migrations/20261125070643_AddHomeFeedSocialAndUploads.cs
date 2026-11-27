using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHomeFeedSocialAndUploads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "content_report",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reporter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolution = table.Column<string>(type: "text", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_content_report", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "feed_comment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    root_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text = table.Column<string>(type: "character varying(280)", maxLength: 280, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feed_comment", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "feed_idempotency",
                columns: table => new
                {
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "text", nullable: false),
                    key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_hash = table.Column<string>(type: "text", nullable: false),
                    result = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feed_idempotency", x => new { x.actor_id, x.operation, x.key });
                });

            migrationBuilder.CreateTable(
                name: "feed_media_upload_requests",
                columns: table => new
                {
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    media_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feed_media_upload_requests", x => new { x.owner_id, x.key });
                    table.ForeignKey(
                        name: "fk_feed_media_upload_requests_feed_media_assets_media_id",
                        column: x => x.media_id,
                        principalTable: "feed_media_assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "feed_mention",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: true),
                    comment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start = table.Column<int>(type: "integer", nullable: false),
                    length = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feed_mention", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "feed_notification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: true),
                    comment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    source_event_id = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feed_notification", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "feed_relationship",
                columns: table => new
                {
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feed_relationship", x => new { x.actor_id, x.target_id, x.kind });
                });

            migrationBuilder.CreateTable(
                name: "moderation_audit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    permission = table.Column<string>(type: "text", nullable: false),
                    before = table.Column<string>(type: "text", nullable: false),
                    after = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_moderation_audit", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "post_media",
                columns: table => new
                {
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    media_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_post_media", x => new { x.post_id, x.media_id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_content_report_reporter_id_post_id",
                table: "content_report",
                columns: new[] { "reporter_id", "post_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_content_report_status_created_at",
                table: "content_report",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_feed_comment_post_id_root_id_created_at_id",
                table: "feed_comment",
                columns: new[] { "post_id", "root_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_feed_media_upload_requests_media_id",
                table: "feed_media_upload_requests",
                column: "media_id");

            migrationBuilder.CreateIndex(
                name: "ix_feed_mention_comment_id",
                table: "feed_mention",
                column: "comment_id");

            migrationBuilder.CreateIndex(
                name: "ix_feed_mention_post_id",
                table: "feed_mention",
                column: "post_id");

            migrationBuilder.CreateIndex(
                name: "ix_feed_notification_recipient_id_created_at_id",
                table: "feed_notification",
                columns: new[] { "recipient_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_feed_notification_recipient_id_kind_source_event_id",
                table: "feed_notification",
                columns: new[] { "recipient_id", "kind", "source_event_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_feed_relationship_target_id_kind",
                table: "feed_relationship",
                columns: new[] { "target_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "ix_post_media_media_id",
                table: "post_media",
                column: "media_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_post_media_post_id_sort_order",
                table: "post_media",
                columns: new[] { "post_id", "sort_order" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "content_report");

            migrationBuilder.DropTable(
                name: "feed_comment");

            migrationBuilder.DropTable(
                name: "feed_idempotency");

            migrationBuilder.DropTable(
                name: "feed_media_upload_requests");

            migrationBuilder.DropTable(
                name: "feed_mention");

            migrationBuilder.DropTable(
                name: "feed_notification");

            migrationBuilder.DropTable(
                name: "feed_relationship");

            migrationBuilder.DropTable(
                name: "moderation_audit");

            migrationBuilder.DropTable(
                name: "post_media");
        }
    }
}
