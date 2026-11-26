using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClubVenuePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "time_zone_id",
                table: "venues",
                type: "text",
                nullable: false,
                defaultValue: "Asia/Bangkok");

            migrationBuilder.AddColumn<string>(
                name: "customer_message",
                table: "gigs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ends_at_utc",
                table: "gigs",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<List<Guid>>(
                name: "genre_ids",
                table: "gigs",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "ARRAY[]::uuid[]");

            migrationBuilder.AddColumn<string>(
                name: "image_url",
                table: "gigs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "internal_note",
                table: "gigs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "occurrence_date",
                table: "gigs",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "series_id",
                table: "gigs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "stage_id",
                table: "gigs",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "stage_name",
                table: "gigs",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "starts_at_utc",
                table: "gigs",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<bool>(
                name: "starts_next_day",
                table: "gigs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "status",
                table: "gigs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "gigs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "is_reviewed",
                table: "artists",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "source_venue_id",
                table: "artists",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "artists",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "club_audit_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    before = table.Column<string>(type: "text", nullable: true),
                    after = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_club_audit_entries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "club_roles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    permission = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_club_roles", x => x.id);
                    table.UniqueConstraint("ak_club_roles_venue_id_id", x => new { x.venue_id, x.id });
                    table.CheckConstraint("ck_club_roles_permission", "permission !~ '[^01]'");
                });

            migrationBuilder.CreateTable(
                name: "venue_memberships",
                columns: table => new
                {
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_venue_memberships", x => new { x.venue_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_venue_memberships_club_roles_venue_id_role_id",
                        columns: x => new { x.venue_id, x.role_id },
                        principalTable: "club_roles",
                        principalColumns: new[] { "venue_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_gigs_series_id_occurrence_date",
                table: "gigs",
                columns: new[] { "series_id", "occurrence_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_club_audit_entries_venue_id_at",
                table: "club_audit_entries",
                columns: new[] { "venue_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_club_roles_venue_id_name",
                table: "club_roles",
                columns: new[] { "venue_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_venue_memberships_venue_id_role_id",
                table: "venue_memberships",
                columns: new[] { "venue_id", "role_id" });
            migrationBuilder.Sql("""
                UPDATE venues SET time_zone_id = 'Asia/Bangkok';
                UPDATE artists SET is_reviewed = true, version = 1;
                UPDATE gigs SET stage_id = venue_id, stage_name = 'เวทีหลัก', version = 1,
                    status = CASE WHEN is_cancelled THEN 2 ELSE 1 END,
                    starts_at_utc = (date + starts_at) AT TIME ZONE 'Asia/Bangkok',
                    ends_at_utc = ((date + ends_at) + CASE WHEN ends_at <= starts_at THEN interval '1 day' ELSE interval '0' END) AT TIME ZONE 'Asia/Bangkok';
                DO $$
                DECLARE conflict RECORD;
                BEGIN
                    SELECT a.id AS first_id, b.id AS second_id INTO conflict FROM gigs a JOIN gigs b
                      ON a.venue_id = b.venue_id AND a.stage_id = b.stage_id AND a.id < b.id
                      AND a.starts_at_utc < b.ends_at_utc AND b.starts_at_utc < a.ends_at_utc
                      WHERE a.status = 1 AND b.status = 1 LIMIT 1;
                    IF FOUND THEN
                      RAISE EXCEPTION 'Resolve overlapping published gigs % and % before retrying the migration', conflict.first_id, conflict.second_id;
                    END IF;
                END $$;
                CREATE EXTENSION IF NOT EXISTS btree_gist;
                ALTER TABLE gigs ADD CONSTRAINT gigs_published_stage_window EXCLUDE USING gist
                  (venue_id WITH =, stage_id WITH =, tstzrange(starts_at_utc, ends_at_utc, '[)') WITH &&) WHERE (status = 1);
                ALTER TABLE club_roles ADD FOREIGN KEY (venue_id) REFERENCES venues(id);
                CREATE FUNCTION cozy_seed_venue_team(branch uuid, owner_id uuid) RETURNS void LANGUAGE plpgsql AS $$
                BEGIN
                    INSERT INTO club_roles (id, venue_id, name, permission, version)
                    SELECT gen_random_uuid(), branch, r.name, r.mask, 1 FROM (VALUES
                      ('Owner', '111111111111111'), ('Manager', '111110111111111'),
                      ('Scheduler', '110100010000000'), ('FrontDesk', '100100000011000')) AS r(name, mask)
                    ON CONFLICT (venue_id, name) DO NOTHING;
                    INSERT INTO venue_memberships (venue_id, user_id, role_id, is_active, version)
                    SELECT branch, owner_id, id, true, 1 FROM club_roles WHERE venue_id = branch AND name = 'Owner'
                    ON CONFLICT (venue_id, user_id) DO NOTHING;
                END $$;
                SELECT cozy_seed_venue_team(id, owner_user_id) FROM venues;
                CREATE FUNCTION cozy_seed_new_venue() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    PERFORM cozy_seed_venue_team(NEW.id, NEW.owner_user_id);
                    RETURN NEW;
                END $$;
                CREATE TRIGGER seed_club_roles AFTER INSERT ON venues FOR EACH ROW EXECUTE FUNCTION cozy_seed_new_venue();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER seed_club_roles ON venues;
                DROP FUNCTION cozy_seed_new_venue();
                DROP FUNCTION cozy_seed_venue_team(uuid, uuid);
                ALTER TABLE gigs DROP CONSTRAINT gigs_published_stage_window;
                """);

            migrationBuilder.DropTable(
                name: "club_audit_entries");

            migrationBuilder.DropTable(
                name: "venue_memberships");

            migrationBuilder.DropTable(
                name: "club_roles");

            migrationBuilder.DropIndex(
                name: "ix_gigs_series_id_occurrence_date",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "time_zone_id",
                table: "venues");

            migrationBuilder.DropColumn(
                name: "customer_message",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "ends_at_utc",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "genre_ids",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "image_url",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "internal_note",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "occurrence_date",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "series_id",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "stage_id",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "stage_name",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "starts_at_utc",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "starts_next_day",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "status",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "version",
                table: "gigs");

            migrationBuilder.DropColumn(
                name: "is_reviewed",
                table: "artists");

            migrationBuilder.DropColumn(
                name: "source_venue_id",
                table: "artists");

            migrationBuilder.DropColumn(
                name: "version",
                table: "artists");
        }
    }
}
