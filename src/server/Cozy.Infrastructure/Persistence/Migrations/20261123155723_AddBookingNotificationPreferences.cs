using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingNotificationPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "booking_inbox_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gig_id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    performance_version = table.Column<int>(type: "integer", nullable: false),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_booking_inbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "booking_inbox_preferences",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_booking_inbox_preferences", x => new { x.user_id, x.venue_id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_booking_inbox_messages_user_id_venue_id_gig_id_kind_perform~",
                table: "booking_inbox_messages",
                columns: new[] { "user_id", "venue_id", "gig_id", "kind", "performance_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_booking_inbox_messages_user_id_venue_id_kind_delivered_at",
                table: "booking_inbox_messages",
                columns: new[] { "user_id", "venue_id", "kind", "delivered_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "booking_inbox_messages");

            migrationBuilder.DropTable(
                name: "booking_inbox_preferences");
        }
    }
}
