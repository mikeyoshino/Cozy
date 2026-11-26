using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class VenueBookingNights : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.AddColumn<Guid>(
          name: "plan_revision_id",
          table: "venue_floor_plans",
          type: "uuid",
          nullable: true);

      migrationBuilder.AddColumn<int>(
          name: "booking_version",
          table: "ticket_types",
          type: "integer",
          nullable: false,
          defaultValue: 0);

      migrationBuilder.AddColumn<int>(
          name: "max_per_booking",
          table: "ticket_types",
          type: "integer",
          nullable: true);

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "sale_from",
          table: "ticket_types",
          type: "timestamp with time zone",
          nullable: true);

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "sale_until",
          table: "ticket_types",
          type: "timestamp with time zone",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "zone",
          table: "ticket_types",
          type: "text",
          nullable: true);

      migrationBuilder.AddColumn<TimeOnly[]>(
          name: "allowed_arrivals",
          table: "table_sessions",
          type: "time without time zone[]",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "basis",
          table: "table_sessions",
          type: "text",
          nullable: true);

      migrationBuilder.AddColumn<decimal>(
          name: "deposit",
          table: "table_sessions",
          type: "numeric(12,2)",
          precision: 12,
          scale: 2,
          nullable: true);

      migrationBuilder.AddColumn<Guid>(
          name: "physical_table_id",
          table: "table_sessions",
          type: "uuid",
          nullable: true);

      migrationBuilder.AddColumn<Guid>(
          name: "plan_revision_id",
          table: "table_sessions",
          type: "uuid",
          nullable: true);

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "sale_from",
          table: "table_sessions",
          type: "timestamp with time zone",
          nullable: true);

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "sale_until",
          table: "table_sessions",
          type: "timestamp with time zone",
          nullable: true);

      migrationBuilder.AddColumn<DateOnly>(
          name: "service_date",
          table: "table_sessions",
          type: "date",
          nullable: true);

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "accepted_at",
          table: "promotion_reservations",
          type: "timestamp with time zone",
          nullable: true);

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "arrival_at",
          table: "promotion_reservations",
          type: "timestamp with time zone",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "booking_name",
          table: "promotion_reservations",
          type: "text",
          nullable: true);

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "checkout_started_at",
          table: "promotion_reservations",
          type: "timestamp with time zone",
          nullable: true);

      migrationBuilder.AddColumn<DateTimeOffset>(
          name: "first_performance_at",
          table: "promotion_reservations",
          type: "timestamp with time zone",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "intent_hash",
          table: "promotion_reservations",
          type: "text",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "money_json",
          table: "promotion_reservations",
          type: "jsonb",
          nullable: true);

      migrationBuilder.AddColumn<decimal>(
          name: "paid_amount",
          table: "promotion_reservations",
          type: "numeric(14,2)",
          precision: 14,
          scale: 2,
          nullable: false,
          defaultValue: 0m);

      migrationBuilder.AddColumn<int>(
          name: "party_size",
          table: "promotion_reservations",
          type: "integer",
          nullable: true);

      migrationBuilder.AddColumn<int>(
          name: "policy_version",
          table: "promotion_reservations",
          type: "integer",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "product_kind",
          table: "promotion_reservations",
          type: "text",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "reference",
          table: "promotion_reservations",
          type: "text",
          nullable: true);

      migrationBuilder.AddColumn<DateOnly>(
          name: "service_date",
          table: "promotion_reservations",
          type: "date",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "status_reason",
          table: "promotion_reservations",
          type: "text",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "time_zone_id",
          table: "promotion_reservations",
          type: "text",
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "venue_name",
          table: "promotion_reservations",
          type: "text",
          nullable: true);

      migrationBuilder.CreateTable(
          name: "booking_date_exceptions",
          columns: table => new
          {
            venue_id = table.Column<Guid>(type: "uuid", nullable: false),
            service_date = table.Column<DateOnly>(type: "date", nullable: false),
            details_json = table.Column<string>(type: "jsonb", nullable: false),
            version = table.Column<int>(type: "integer", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("pk_booking_date_exceptions", x => new { x.venue_id, x.service_date });
          });

      migrationBuilder.CreateTable(
          name: "booking_lines",
          columns: table => new
          {
            id = table.Column<Guid>(type: "uuid", nullable: false),
            reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
            source_id = table.Column<Guid>(type: "uuid", nullable: false),
            name = table.Column<string>(type: "text", nullable: false),
            quantity = table.Column<int>(type: "integer", nullable: false),
            unit_price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
            inclusions = table.Column<string[]>(type: "text[]", nullable: false),
            order_id = table.Column<Guid>(type: "uuid", nullable: true)
          },
          constraints: table =>
          {
            table.PrimaryKey("pk_booking_lines", x => x.id);
            table.CheckConstraint("ck_booking_line_value", "quantity > 0 AND unit_price >= 0");
            table.ForeignKey(
                      name: "fk_booking_lines_promotion_reservations_reservation_id",
                      column: x => x.reservation_id,
                      principalTable: "promotion_reservations",
                      principalColumn: "id",
                      onDelete: ReferentialAction.Cascade);
          });

      migrationBuilder.CreateTable(
          name: "booking_payment_attempts",
          columns: table => new
          {
            id = table.Column<Guid>(type: "uuid", nullable: false),
            currency = table.Column<string>(type: "text", nullable: false),
            recipient = table.Column<string>(type: "text", nullable: false),
            expected_amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
            started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("pk_booking_payment_attempts", x => x.id);
            table.ForeignKey(
                      name: "fk_booking_payment_attempts_promotion_reservations_id",
                      column: x => x.id,
                      principalTable: "promotion_reservations",
                      principalColumn: "id",
                      onDelete: ReferentialAction.Cascade);
          });

      migrationBuilder.CreateTable(
          name: "inventory_generation_receipts",
          columns: table => new
          {
            actor_id = table.Column<Guid>(type: "uuid", nullable: false),
            request_key = table.Column<Guid>(type: "uuid", nullable: false),
            venue_id = table.Column<Guid>(type: "uuid", nullable: false),
            fingerprint = table.Column<string>(type: "text", nullable: false),
            result_json = table.Column<string>(type: "jsonb", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("pk_inventory_generation_receipts", x => new { x.actor_id, x.request_key });
          });

      migrationBuilder.CreateTable(
          name: "payment_case_resolutions",
          columns: table => new
          {
            receipt_id = table.Column<string>(type: "text", nullable: false),
            venue_id = table.Column<Guid>(type: "uuid", nullable: false),
            actor_id = table.Column<Guid>(type: "uuid", nullable: false),
            request_key = table.Column<Guid>(type: "uuid", nullable: false),
            disposition = table.Column<string>(type: "text", nullable: false),
            evidence_ref = table.Column<string>(type: "text", nullable: false),
            note = table.Column<string>(type: "text", nullable: false),
            resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("pk_payment_case_resolutions", x => x.receipt_id);
            table.ForeignKey(
                      name: "fk_payment_case_resolutions_provider_receipts_receipt_id",
                      column: x => x.receipt_id,
                      principalTable: "provider_receipts",
                      principalColumn: "id",
                      onDelete: ReferentialAction.Cascade);
          });

      migrationBuilder.CreateTable(
          name: "venue_booking_settings",
          columns: table => new
          {
            venue_id = table.Column<Guid>(type: "uuid", nullable: false),
            settings_json = table.Column<string>(type: "jsonb", nullable: false),
            version = table.Column<int>(type: "integer", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("pk_venue_booking_settings", x => x.venue_id);
          });

      migrationBuilder.CreateTable(
          name: "venue_floor_revisions",
          columns: table => new
          {
            id = table.Column<Guid>(type: "uuid", nullable: false),
            venue_id = table.Column<Guid>(type: "uuid", nullable: false),
            plan_id = table.Column<Guid>(type: "uuid", nullable: false),
            version = table.Column<int>(type: "integer", nullable: false),
            objects_json = table.Column<string>(type: "jsonb", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("pk_venue_floor_revisions", x => x.id);
            table.UniqueConstraint("ak_venue_floor_revisions_venue_id_id", x => new { x.venue_id, x.id });
          });

      migrationBuilder.CreateTable(
          name: "venue_physical_tables",
          columns: table => new
          {
            id = table.Column<Guid>(type: "uuid", nullable: false),
            venue_id = table.Column<Guid>(type: "uuid", nullable: false),
            code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
            retired = table.Column<bool>(type: "boolean", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("pk_venue_physical_tables", x => x.id);
            table.UniqueConstraint("ak_venue_physical_tables_venue_id_id", x => new { x.venue_id, x.id });
          });

      migrationBuilder.CreateTable(
          name: "booking_nights",
          columns: table => new
          {
            venue_id = table.Column<Guid>(type: "uuid", nullable: false),
            service_date = table.Column<DateOnly>(type: "date", nullable: false),
            published = table.Column<bool>(type: "boolean", nullable: false),
            plan_revision_id = table.Column<Guid>(type: "uuid", nullable: true),
            enabled_products = table.Column<string[]>(type: "text[]", nullable: false),
            version = table.Column<int>(type: "integer", nullable: false)
          },
          constraints: table =>
          {
            table.PrimaryKey("pk_booking_nights", x => new { x.venue_id, x.service_date });
            table.ForeignKey(
                      name: "fk_booking_nights_venue_floor_revisions_venue_id_plan_revision~",
                      columns: x => new { x.venue_id, x.plan_revision_id },
                      principalTable: "venue_floor_revisions",
                      principalColumns: new[] { "venue_id", "id" },
                      onDelete: ReferentialAction.Restrict);
          });

      migrationBuilder.CreateIndex(
          name: "ix_table_sessions_venue_id_physical_table_id_service_date",
          table: "table_sessions",
          columns: new[] { "venue_id", "physical_table_id", "service_date" },
          unique: true);

      migrationBuilder.CreateIndex(
          name: "ix_table_sessions_venue_id_plan_revision_id",
          table: "table_sessions",
          columns: new[] { "venue_id", "plan_revision_id" });

      migrationBuilder.CreateIndex(
          name: "ix_table_sessions_venue_id_service_date",
          table: "table_sessions",
          columns: new[] { "venue_id", "service_date" });

      migrationBuilder.CreateIndex(
          name: "ix_promotion_reservations_reference",
          table: "promotion_reservations",
          column: "reference",
          unique: true);

      migrationBuilder.CreateIndex(
          name: "ix_promotion_reservations_user_id_created_at_id",
          table: "promotion_reservations",
          columns: new[] { "user_id", "created_at", "id" });

      migrationBuilder.CreateIndex(
          name: "ix_promotion_reservations_venue_id_service_date_arrival_at_id",
          table: "promotion_reservations",
          columns: new[] { "venue_id", "service_date", "arrival_at", "id" });

      migrationBuilder.CreateIndex(
          name: "ix_booking_lines_order_id",
          table: "booking_lines",
          column: "order_id",
          unique: true);

      migrationBuilder.CreateIndex(
          name: "ix_booking_lines_reservation_id_source_id",
          table: "booking_lines",
          columns: new[] { "reservation_id", "source_id" },
          unique: true);

      migrationBuilder.CreateIndex(
          name: "ix_booking_nights_venue_id_plan_revision_id",
          table: "booking_nights",
          columns: new[] { "venue_id", "plan_revision_id" });

      migrationBuilder.CreateIndex(
          name: "ix_payment_case_resolutions_actor_id_request_key",
          table: "payment_case_resolutions",
          columns: new[] { "actor_id", "request_key" },
          unique: true);

      migrationBuilder.CreateIndex(
          name: "ix_venue_floor_revisions_venue_id_plan_id_version",
          table: "venue_floor_revisions",
          columns: new[] { "venue_id", "plan_id", "version" },
          unique: true);

      migrationBuilder.AddForeignKey(
          name: "fk_table_sessions_venue_floor_revisions_venue_id_plan_revision~",
          table: "table_sessions",
          columns: new[] { "venue_id", "plan_revision_id" },
          principalTable: "venue_floor_revisions",
          principalColumns: new[] { "venue_id", "id" },
          onDelete: ReferentialAction.Restrict);

      migrationBuilder.AddForeignKey(
          name: "fk_table_sessions_venue_physical_tables_venue_id_physical_tabl~",
          table: "table_sessions",
          columns: new[] { "venue_id", "physical_table_id" },
          principalTable: "venue_physical_tables",
          principalColumns: new[] { "venue_id", "id" },
          onDelete: ReferentialAction.Restrict);

      migrationBuilder.Sql("""
                UPDATE venue_floor_plans AS p SET plan_revision_id = gen_random_uuid(),
                  tables_json = COALESCE((
                    SELECT jsonb_agg(obj || jsonb_build_object('ObjectId', gen_random_uuid()) ||
                      CASE WHEN coalesce(obj->>'Kind','rect') IN ('rect','round','sofa')
                        THEN jsonb_build_object('TableId', gen_random_uuid()) ELSE '{}'::jsonb END ORDER BY ord)
                    FROM jsonb_array_elements(p.tables_json) WITH ORDINALITY AS a(obj, ord)
                  ), '[]'::jsonb)
                WHERE plan_revision_id IS NULL;
                INSERT INTO venue_physical_tables(id,venue_id,code,retired)
                  SELECT (obj->>'TableId')::uuid,p.venue_id,trim(obj->>'Label'),false
                  FROM venue_floor_plans p CROSS JOIN LATERAL jsonb_array_elements(p.tables_json) obj
                  WHERE obj->>'TableId' IS NOT NULL;
                INSERT INTO venue_floor_revisions(id,venue_id,plan_id,version,objects_json)
                  SELECT plan_revision_id,venue_id,id,version,tables_json FROM venue_floor_plans;
                CREATE VIEW booking_inventory_mapping_review AS
                  SELECT s.id AS session_id,s.venue_id,s.table_code,s.starts_at,s.ends_at,
                    count(t.id) AS candidate_count,
                    CASE count(t.id) WHEN 0 THEN 'Missing' WHEN 1 THEN 'ReviewLegacyTerms' ELSE 'Ambiguous' END AS reason
                  FROM table_sessions s LEFT JOIN venue_physical_tables t
                    ON t.venue_id=s.venue_id AND NOT t.retired AND lower(trim(t.code))=lower(trim(s.table_code))
                  WHERE s.service_date IS NULL
                  GROUP BY s.id,s.venue_id,s.table_code,s.starts_at,s.ends_at;
                CREATE TRIGGER cozy_booking_night_changed AFTER INSERT OR UPDATE OR DELETE ON booking_nights
                  FOR EACH ROW EXECUTE FUNCTION cozy_notify_venue_change();
                CREATE TRIGGER cozy_booking_hours_changed AFTER INSERT OR UPDATE OR DELETE ON venue_booking_settings
                  FOR EACH ROW EXECUTE FUNCTION cozy_notify_venue_change();
                CREATE TRIGGER cozy_booking_exception_changed AFTER INSERT OR UPDATE OR DELETE ON booking_date_exceptions
                  FOR EACH ROW EXECUTE FUNCTION cozy_notify_venue_change();
                """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.Sql("DROP VIEW booking_inventory_mapping_review;");
      migrationBuilder.DropForeignKey(
          name: "fk_table_sessions_venue_floor_revisions_venue_id_plan_revision~",
          table: "table_sessions");

      migrationBuilder.DropForeignKey(
          name: "fk_table_sessions_venue_physical_tables_venue_id_physical_tabl~",
          table: "table_sessions");

      migrationBuilder.DropTable(
          name: "booking_date_exceptions");

      migrationBuilder.DropTable(
          name: "booking_lines");

      migrationBuilder.DropTable(
          name: "booking_nights");

      migrationBuilder.DropTable(
          name: "booking_payment_attempts");

      migrationBuilder.DropTable(
          name: "inventory_generation_receipts");

      migrationBuilder.DropTable(
          name: "payment_case_resolutions");

      migrationBuilder.DropTable(
          name: "venue_booking_settings");

      migrationBuilder.DropTable(
          name: "venue_physical_tables");

      migrationBuilder.DropTable(
          name: "venue_floor_revisions");

      migrationBuilder.DropIndex(
          name: "ix_table_sessions_venue_id_physical_table_id_service_date",
          table: "table_sessions");

      migrationBuilder.DropIndex(
          name: "ix_table_sessions_venue_id_plan_revision_id",
          table: "table_sessions");

      migrationBuilder.DropIndex(
          name: "ix_table_sessions_venue_id_service_date",
          table: "table_sessions");

      migrationBuilder.DropIndex(
          name: "ix_promotion_reservations_reference",
          table: "promotion_reservations");

      migrationBuilder.DropIndex(
          name: "ix_promotion_reservations_user_id_created_at_id",
          table: "promotion_reservations");

      migrationBuilder.DropIndex(
          name: "ix_promotion_reservations_venue_id_service_date_arrival_at_id",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "plan_revision_id",
          table: "venue_floor_plans");

      migrationBuilder.DropColumn(
          name: "booking_version",
          table: "ticket_types");

      migrationBuilder.DropColumn(
          name: "max_per_booking",
          table: "ticket_types");

      migrationBuilder.DropColumn(
          name: "sale_from",
          table: "ticket_types");

      migrationBuilder.DropColumn(
          name: "sale_until",
          table: "ticket_types");

      migrationBuilder.DropColumn(
          name: "zone",
          table: "ticket_types");

      migrationBuilder.DropColumn(
          name: "allowed_arrivals",
          table: "table_sessions");

      migrationBuilder.DropColumn(
          name: "basis",
          table: "table_sessions");

      migrationBuilder.DropColumn(
          name: "deposit",
          table: "table_sessions");

      migrationBuilder.DropColumn(
          name: "physical_table_id",
          table: "table_sessions");

      migrationBuilder.DropColumn(
          name: "plan_revision_id",
          table: "table_sessions");

      migrationBuilder.DropColumn(
          name: "sale_from",
          table: "table_sessions");

      migrationBuilder.DropColumn(
          name: "sale_until",
          table: "table_sessions");

      migrationBuilder.DropColumn(
          name: "service_date",
          table: "table_sessions");

      migrationBuilder.DropColumn(
          name: "accepted_at",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "arrival_at",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "booking_name",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "checkout_started_at",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "first_performance_at",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "intent_hash",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "money_json",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "paid_amount",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "party_size",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "policy_version",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "product_kind",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "reference",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "service_date",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "status_reason",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "time_zone_id",
          table: "promotion_reservations");

      migrationBuilder.DropColumn(
          name: "venue_name",
          table: "promotion_reservations");
    }
  }
}
