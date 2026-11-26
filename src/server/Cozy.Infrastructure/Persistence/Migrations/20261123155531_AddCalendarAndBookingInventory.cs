using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCalendarAndBookingInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "approved_campaigns",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    approved_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_approved_campaigns", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "performance_follow_ups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    gig_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_performance_follow_ups", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "promotion_templates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terms_json = table.Column<string>(type: "jsonb", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "schedule_receipts",
                columns: table => new
                {
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<Guid>(type: "uuid", nullable: false),
                    request_hash = table.Column<string>(type: "text", nullable: false),
                    result_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schedule_receipts", x => new { x.venue_id, x.actor_id, x.key });
                });

            migrationBuilder.CreateTable(
                name: "table_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    table_code = table.Column<string>(type: "text", nullable: false),
                    zone = table.Column<string>(type: "text", nullable: false),
                    price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    on_sale = table.Column<bool>(type: "boolean", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    gig_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_table_sessions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "venue_stages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_venue_stages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "live_offers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    promotion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terms_json = table.Column<string>(type: "jsonb", nullable: false),
                    is_flash = table.Column<bool>(type: "boolean", nullable: false),
                    paused = table.Column<bool>(type: "boolean", nullable: false),
                    ended = table.Column<bool>(type: "boolean", nullable: false),
                    quota = table.Column<int>(type: "integer", nullable: true),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_live_offers", x => x.id);
                    table.ForeignKey(
                        name: "fk_live_offers_promotion_templates_promotion_id",
                        column: x => x.promotion_id,
                        principalTable: "promotion_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "commerce_receipts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_key = table.Column<Guid>(type: "uuid", nullable: false),
                    payload = table.Column<string>(type: "text", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_commerce_receipts", x => x.id);
                    table.ForeignKey(
                        name: "fk_commerce_receipts_live_offers_offer_id",
                        column: x => x.offer_id,
                        principalTable: "live_offers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "deal_engagements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    viewer = table.Column<string>(type: "text", nullable: false),
                    is_click = table.Column<bool>(type: "boolean", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deal_engagements", x => x.id);
                    table.ForeignKey(
                        name: "fk_deal_engagements_live_offers_deal_id",
                        column: x => x.deal_id,
                        principalTable: "live_offers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "promotion_reservations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_key = table.Column<Guid>(type: "uuid", nullable: false),
                    deal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    gig_id = table.Column<Guid>(type: "uuid", nullable: true),
                    inventory_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ticket_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    original_price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    table_code = table.Column<string>(type: "text", nullable: true),
                    terms = table.Column<string>(type: "text", nullable: false),
                    sponsor = table.Column<string>(type: "text", nullable: false),
                    use_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    use_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    checkout_url = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_reservations", x => x.id);
                    table.ForeignKey(
                        name: "fk_promotion_reservations_live_offers_deal_id",
                        column: x => x.deal_id,
                        principalTable: "live_offers",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_promotion_reservations_table_sessions_inventory_id",
                        column: x => x.inventory_id,
                        principalTable: "table_sessions",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "booking_benefits",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    terms = table.Column<string>(type: "text", nullable: false),
                    sponsor = table.Column<string>(type: "text", nullable: false),
                    price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    use_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    use_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_booking_benefits", x => x.id);
                    table.ForeignKey(
                        name: "fk_booking_benefits_promotion_reservations_id",
                        column: x => x.id,
                        principalTable: "promotion_reservations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "provider_receipts",
                columns: table => new
                {
                    id = table.Column<string>(type: "text", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transaction_id = table.Column<string>(type: "text", nullable: false),
                    recipient = table.Column<string>(type: "text", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "text", nullable: false),
                    paid = table.Column<bool>(type: "boolean", nullable: false),
                    needs_reconciliation = table.Column<bool>(type: "boolean", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_provider_receipts", x => x.id);
                    table.ForeignKey(
                        name: "fk_provider_receipts_promotion_reservations_reservation_id",
                        column: x => x.reservation_id,
                        principalTable: "promotion_reservations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "redemptions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    staff_id = table.Column<Guid>(type: "uuid", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_redemptions", x => x.id);
                    table.ForeignKey(
                        name: "fk_redemptions_booking_benefits_id",
                        column: x => x.id,
                        principalTable: "booking_benefits",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_approved_campaigns_venue_id",
                table: "approved_campaigns",
                column: "venue_id");

            migrationBuilder.CreateIndex(
                name: "ix_booking_benefits_code",
                table: "booking_benefits",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_commerce_receipts_actor_id_request_key",
                table: "commerce_receipts",
                columns: new[] { "actor_id", "request_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_commerce_receipts_offer_id",
                table: "commerce_receipts",
                column: "offer_id");

            migrationBuilder.CreateIndex(
                name: "ix_deal_engagements_deal_id_viewer",
                table: "deal_engagements",
                columns: new[] { "deal_id", "viewer" },
                unique: true,
                filter: "NOT is_click");

            migrationBuilder.CreateIndex(
                name: "ix_deal_engagements_deal_id_viewer_event_id",
                table: "deal_engagements",
                columns: new[] { "deal_id", "viewer", "event_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_live_offers_promotion_id",
                table: "live_offers",
                column: "promotion_id");

            migrationBuilder.CreateIndex(
                name: "ix_live_offers_venue_id_ends_at",
                table: "live_offers",
                columns: new[] { "venue_id", "ends_at" });

            migrationBuilder.CreateIndex(
                name: "ix_performance_follow_ups_gig_id_version_reservation_id",
                table: "performance_follow_ups",
                columns: new[] { "gig_id", "version", "reservation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_promotion_reservations_deal_id",
                table: "promotion_reservations",
                column: "deal_id");

            migrationBuilder.CreateIndex(
                name: "ix_promotion_reservations_inventory_id",
                table: "promotion_reservations",
                column: "inventory_id",
                unique: true,
                filter: "inventory_id IS NOT NULL AND status IN ('Held', 'Confirmed')");

            migrationBuilder.CreateIndex(
                name: "ix_promotion_reservations_user_id_request_key",
                table: "promotion_reservations",
                columns: new[] { "user_id", "request_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_promotion_reservations_venue_id_status_expires_at",
                table: "promotion_reservations",
                columns: new[] { "venue_id", "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_promotion_templates_venue_id",
                table: "promotion_templates",
                column: "venue_id");

            migrationBuilder.CreateIndex(
                name: "ix_provider_receipts_reservation_id",
                table: "provider_receipts",
                column: "reservation_id");

            migrationBuilder.CreateIndex(
                name: "ix_provider_receipts_transaction_id",
                table: "provider_receipts",
                column: "transaction_id");

            migrationBuilder.CreateIndex(
                name: "ix_table_sessions_venue_id_table_code_starts_at",
                table: "table_sessions",
                columns: new[] { "venue_id", "table_code", "starts_at" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_venue_stages_venue_id_name",
                table: "venue_stages",
                columns: new[] { "venue_id", "name" },
                unique: true);
            migrationBuilder.Sql("""
                ALTER TABLE table_sessions ADD CONSTRAINT table_session_window EXCLUDE USING gist
                  (venue_id WITH =, table_code WITH =, tstzrange(starts_at, ends_at, '[)') WITH &&);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "approved_campaigns");

            migrationBuilder.DropTable(
                name: "commerce_receipts");

            migrationBuilder.DropTable(
                name: "deal_engagements");

            migrationBuilder.DropTable(
                name: "performance_follow_ups");

            migrationBuilder.DropTable(
                name: "provider_receipts");

            migrationBuilder.DropTable(
                name: "redemptions");

            migrationBuilder.DropTable(
                name: "schedule_receipts");

            migrationBuilder.DropTable(
                name: "venue_stages");

            migrationBuilder.DropTable(
                name: "booking_benefits");

            migrationBuilder.DropTable(
                name: "promotion_reservations");

            migrationBuilder.DropTable(
                name: "live_offers");

            migrationBuilder.DropTable(
                name: "table_sessions");

            migrationBuilder.DropTable(
                name: "promotion_templates");
        }
    }
}
