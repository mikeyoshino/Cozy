using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class AddCalendarColors : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      // Series edits may move a published show into a slot vacated by another row in the same transaction.
      migrationBuilder.Sql("""
                ALTER TABLE gigs DROP CONSTRAINT gigs_published_stage_window;
                ALTER TABLE gigs ADD CONSTRAINT gigs_published_stage_window EXCLUDE USING gist
                  (venue_id WITH =, stage_id WITH =, tstzrange(starts_at_utc, ends_at_utc, '[)') WITH &&)
                  WHERE (status = 1) DEFERRABLE INITIALLY DEFERRED;
                """);

      migrationBuilder.AddColumn<string>(
          name: "color",
          table: "gigs",
          type: "character varying(7)",
          maxLength: 7,
          nullable: true);

      migrationBuilder.AddColumn<string>(
          name: "color",
          table: "artists",
          type: "character varying(7)",
          maxLength: 7,
          nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      // Series edits may move a published show into a slot vacated by another row in the same transaction.
      migrationBuilder.Sql("""
                ALTER TABLE gigs DROP CONSTRAINT gigs_published_stage_window;
                ALTER TABLE gigs ADD CONSTRAINT gigs_published_stage_window EXCLUDE USING gist
                  (venue_id WITH =, stage_id WITH =, tstzrange(starts_at_utc, ends_at_utc, '[)') WITH &&)
                  WHERE (status = 1);
                """);

      migrationBuilder.DropColumn(
          name: "color",
          table: "gigs");

      migrationBuilder.DropColumn(
          name: "color",
          table: "artists");
    }
  }
}
