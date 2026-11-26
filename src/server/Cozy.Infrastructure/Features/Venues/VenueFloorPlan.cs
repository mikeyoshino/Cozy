namespace Cozy.Infrastructure.Features.Venues;

using System.Text.Json;
using Cozy.Contracts.Club;

public sealed class VenueFloorPlan
{
  public Guid Id { get; init; }
  public VenueId VenueId { get; init; }
  public string Name { get; private set; } = "";
  public string TablesJson { get; private set; } = "[]";
  public int Version { get; private set; }
  public Guid? PlanRevisionId { get; private set; }

  public void Apply(FloorPlanDetails input)
  {
    Name = input.Name.Trim();
    PlanRevisionId = input.PlanRevisionId;
    TablesJson = JsonSerializer.Serialize(input.Tables.Select(table => table with { Label = table.Label.Trim() }));
    Version++;
  }

  public FloorPlanDetails Details()
  {
    return new(Id, Name, JsonSerializer.Deserialize<FloorTable[]>(TablesJson)!, Version) { PlanRevisionId = PlanRevisionId };
  }
}

public sealed class VenueFloorPlanConfiguration : IEntityTypeConfiguration<VenueFloorPlan>
{
  public void Configure(EntityTypeBuilder<VenueFloorPlan> builder)
  {
    builder.ToTable("venue_floor_plans");
    builder.HasKey(plan => new { plan.VenueId, plan.Id });
    builder.Property(plan => plan.VenueId).HasConversion(id => id.Value, value => new VenueId(value));
    builder.HasOne<Venue>().WithMany().HasForeignKey(plan => plan.VenueId);
    builder.Property(plan => plan.Name).HasMaxLength(FloorPlanDetails.NameLimit);
    builder.Property(plan => plan.TablesJson).HasColumnType("jsonb");
    builder.Property(plan => plan.Version).IsConcurrencyToken();
  }
}
