using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNativePromptPayBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "payment_email",
                table: "promotion_reservations",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payment_method",
                table: "promotion_reservations",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payment_qr_data",
                table: "promotion_reservations",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_intent_id",
                table: "promotion_reservations",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "payment_email",
                table: "promotion_reservations");

            migrationBuilder.DropColumn(
                name: "payment_method",
                table: "promotion_reservations");

            migrationBuilder.DropColumn(
                name: "payment_qr_data",
                table: "promotion_reservations");

            migrationBuilder.DropColumn(
                name: "provider_intent_id",
                table: "promotion_reservations");
        }
    }
}
