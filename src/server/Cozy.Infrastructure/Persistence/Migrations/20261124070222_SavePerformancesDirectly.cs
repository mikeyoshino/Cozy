using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cozy.Infrastructure.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class SavePerformancesDirectly : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      // Preserve unpublished rows and their booking references as private, read-only history.
      migrationBuilder.Sql("UPDATE gigs SET status = 3 WHERE status = 0;");

      migrationBuilder.AlterColumn<int>(
          name: "status",
          table: "gigs",
          type: "integer",
          nullable: false,
          defaultValue: 1,
          oldClrType: typeof(int),
          oldType: "integer",
          oldDefaultValue: 0);

      migrationBuilder.AddCheckConstraint(
          name: "ck_gigs_status",
          table: "gigs",
          sql: "status IN (1, 2, 3)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropCheckConstraint(
          name: "ck_gigs_status",
          table: "gigs");

      migrationBuilder.Sql("UPDATE gigs SET status = 0 WHERE status = 3;");

      migrationBuilder.AlterColumn<int>(
          name: "status",
          table: "gigs",
          type: "integer",
          nullable: false,
          defaultValue: 0,
          oldClrType: typeof(int),
          oldType: "integer",
          oldDefaultValue: 1);
    }
  }
}
