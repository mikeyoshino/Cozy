using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSocialParties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "parties",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    host_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: true),
                    location = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    time_zone_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    capacity = table.Column<long>(type: "bigint", nullable: false),
                    approved_count = table.Column<long>(type: "bigint", nullable: false),
                    minimum_age = table.Column<int>(type: "integer", nullable: false),
                    maximum_age = table.Column<int>(type: "integer", nullable: true),
                    state = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_parties", x => x.id);
                    table.CheckConstraint("ck_parties_age", "minimum_age >= 20 AND (maximum_age IS NULL OR maximum_age >= minimum_age)");
                    table.CheckConstraint("ck_parties_capacity", "capacity >= 2 AND approved_count >= 1 AND approved_count <= capacity");
                    table.CheckConstraint("ck_parties_times", "ends_at > starts_at");
                    table.ForeignKey(
                        name: "fk_parties__venues_venue_id",
                        column: x => x.venue_id,
                        principalTable: "venues",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_parties_users_host_id",
                        column: x => x.host_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "party_members",
                columns: table => new
                {
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_members", x => new { x.party_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_party_members_parties_party_id",
                        column: x => x.party_id,
                        principalTable: "parties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_party_members_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_parties_host_id",
                table: "parties",
                column: "host_id");

            migrationBuilder.CreateIndex(
                name: "ix_parties_state_starts_at_id",
                table: "parties",
                columns: new[] { "state", "starts_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_parties_venue_id",
                table: "parties",
                column: "venue_id");

            migrationBuilder.CreateIndex(
                name: "ix_party_members_party_id_state_user_id",
                table: "party_members",
                columns: new[] { "party_id", "state", "user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_party_members_user_id_state_party_id",
                table: "party_members",
                columns: new[] { "user_id", "state", "party_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_conversations_parties_party_id",
                table: "conversations",
                column: "party_id",
                principalTable: "parties",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_conversations_parties_party_id",
                table: "conversations");

            migrationBuilder.DropTable(
                name: "party_members");

            migrationBuilder.DropTable(
                name: "parties");
        }
    }
}
