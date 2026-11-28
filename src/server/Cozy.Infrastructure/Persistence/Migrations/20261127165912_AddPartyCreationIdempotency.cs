using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPartyCreationIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_parties_host_id",
                table: "parties");

            migrationBuilder.AddColumn<Guid>(
                name: "client_creation_id",
                table: "parties",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "creation_request_hash",
                table: "parties",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "ix_parties_host_id_client_creation_id",
                table: "parties",
                columns: new[] { "host_id", "client_creation_id" },
                unique: true,
                filter: "client_creation_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_parties_host_id_client_creation_id",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "client_creation_id",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "creation_request_hash",
                table: "parties");

            migrationBuilder.CreateIndex(
                name: "ix_parties_host_id",
                table: "parties",
                column: "host_id");
        }
    }
}
