namespace Cozy.Infrastructure.Persistence.Migrations;

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

[DbContext(typeof(CozyDbContext))]
[Migration("20261124120000_NotifyVenueChanges")]
public sealed class NotifyVenueChanges : Migration
{
  protected override void Up(MigrationBuilder migrationBuilder)
  {
    // PostgreSQL delivers NOTIFY after commit and folds duplicate payloads in the same transaction.
    migrationBuilder.Sql("""
      CREATE FUNCTION cozy_notify_venue_change() RETURNS trigger LANGUAGE plpgsql AS $$
      DECLARE
        affected uuid;
      BEGIN
        IF TG_TABLE_NAME IN ('venues', 'artists') THEN
          PERFORM pg_notify('cozy_venue_changes', 'directory');
        ELSIF TG_TABLE_NAME = 'ticket_types' THEN
          SELECT venue_id INTO affected FROM gigs
          WHERE id = CASE WHEN TG_OP = 'DELETE' THEN OLD.gig_id ELSE NEW.gig_id END;
          IF affected IS NOT NULL THEN
            PERFORM pg_notify('cozy_venue_changes', affected::text);
          END IF;
        ELSE
          IF TG_OP <> 'INSERT' THEN
            PERFORM pg_notify('cozy_venue_changes', OLD.venue_id::text);
          END IF;
          IF TG_OP <> 'DELETE' THEN
            PERFORM pg_notify('cozy_venue_changes', NEW.venue_id::text);
          END IF;
        END IF;
        RETURN NULL;
      END;
      $$;
      CREATE TRIGGER cozy_radar_changed AFTER INSERT OR UPDATE OR DELETE ON venues
        FOR EACH ROW EXECUTE FUNCTION cozy_notify_venue_change();
      CREATE TRIGGER cozy_portrait_changed AFTER UPDATE OR DELETE ON artists
        FOR EACH ROW EXECUTE FUNCTION cozy_notify_venue_change();
      CREATE TRIGGER cozy_schedule_changed AFTER INSERT OR UPDATE OR DELETE ON gigs
        FOR EACH ROW EXECUTE FUNCTION cozy_notify_venue_change();
      CREATE TRIGGER cozy_table_changed AFTER INSERT OR UPDATE OR DELETE ON table_sessions
        FOR EACH ROW EXECUTE FUNCTION cozy_notify_venue_change();
      CREATE TRIGGER cozy_tickets_changed AFTER INSERT OR UPDATE OR DELETE ON ticket_types
        FOR EACH ROW EXECUTE FUNCTION cozy_notify_venue_change();
      CREATE TRIGGER cozy_offer_changed AFTER INSERT OR UPDATE OR DELETE ON live_offers
        FOR EACH ROW EXECUTE FUNCTION cozy_notify_venue_change();
      CREATE TRIGGER cozy_hold_changed AFTER INSERT OR UPDATE OF status OR DELETE ON promotion_reservations
        FOR EACH ROW EXECUTE FUNCTION cozy_notify_venue_change();
      """);
  }

  protected override void Down(MigrationBuilder migrationBuilder)
  {
    migrationBuilder.Sql("""
      DROP TRIGGER cozy_hold_changed ON promotion_reservations;
      DROP TRIGGER cozy_offer_changed ON live_offers;
      DROP TRIGGER cozy_tickets_changed ON ticket_types;
      DROP TRIGGER cozy_table_changed ON table_sessions;
      DROP TRIGGER cozy_schedule_changed ON gigs;
      DROP TRIGGER cozy_portrait_changed ON artists;
      DROP TRIGGER cozy_radar_changed ON venues;
      DROP FUNCTION cozy_notify_venue_change();
      """);
  }
}
