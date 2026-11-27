namespace Cozy.Infrastructure.Persistence.Migrations;

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

[DbContext(typeof(CozyDbContext))]
[Migration("20261126000000_AddMediaOutboxTraceParent")]
public sealed class AddMediaOutboxTraceParent : Migration
{
  protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddColumn<string>(
    name: "trace_parent",
    table: "feed_media_outbox",
    type: "character varying(55)",
    maxLength: 55,
    nullable: true);

  protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(
    name: "trace_parent",
    table: "feed_media_outbox");
}
