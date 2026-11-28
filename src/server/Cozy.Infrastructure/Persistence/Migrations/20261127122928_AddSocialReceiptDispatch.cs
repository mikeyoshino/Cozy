using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSocialReceiptDispatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "recipient_cursor",
                table: "conversation_receipt_leases",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "recipient_cursor",
                table: "conversation_receipt_leases");
        }
    }
}
