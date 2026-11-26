namespace Cozy.Infrastructure.Features.Venues;

using Cozy.Domain.Features.Promotions;

public sealed class VenuePhysicalTable
{
  public Guid Id { get; init; }
  public Guid VenueId { get; init; }
  public string Code { get; set; } = "";
  public bool Retired { get; set; }
}

public sealed class VenueFloorRevision
{
  public Guid Id { get; init; }
  public Guid VenueId { get; init; }
  public Guid PlanId { get; init; }
  public int Version { get; init; }
  public string ObjectsJson { get; init; } = "[]";
}

public sealed class VenueBookingRules
{
  public Guid VenueId { get; init; }
  public string SettingsJson { get; set; } = "{}";
  public int Version { get; set; }
}

public sealed class BookingDateOverride
{
  public Guid VenueId { get; init; }
  public DateOnly ServiceDate { get; init; }
  public string DetailsJson { get; set; } = "{}";
  public int Version { get; set; }
}

public sealed class VenueBookingNight
{
  public Guid VenueId { get; init; }
  public DateOnly ServiceDate { get; init; }
  public bool Published { get; set; }
  public Guid? PlanRevisionId { get; set; }
  public string[] EnabledProducts { get; set; } = [];
  public int Version { get; set; }
}

public sealed class InventoryGenerationReceipt
{
  public Guid ActorId { get; init; }
  public Guid RequestKey { get; init; }
  public Guid VenueId { get; init; }
  public string Fingerprint { get; init; } = "";
  public string ResultJson { get; init; } = "{}";
}

public sealed class BookingCatalogConfiguration : IEntityTypeConfiguration<VenuePhysicalTable>, IEntityTypeConfiguration<VenueFloorRevision>,
  IEntityTypeConfiguration<VenueBookingRules>, IEntityTypeConfiguration<BookingDateOverride>, IEntityTypeConfiguration<VenueBookingNight>,
  IEntityTypeConfiguration<InventoryGenerationReceipt>
{
  public void Configure(EntityTypeBuilder<VenuePhysicalTable> b)
  {
    b.ToTable("venue_physical_tables");
    b.HasKey(x => x.Id);
    b.HasAlternateKey(x => new { x.VenueId, x.Id });
    b.Property(x => x.Code).HasMaxLength(80);
    b.HasMany<TableSession>().WithOne().HasForeignKey(x => new { x.VenueId, x.PhysicalTableId })
      .HasPrincipalKey(x => new { x.VenueId, x.Id }).OnDelete(DeleteBehavior.Restrict);
  }

  public void Configure(EntityTypeBuilder<VenueFloorRevision> b)
  {
    b.ToTable("venue_floor_revisions");
    b.HasKey(x => x.Id);
    b.HasAlternateKey(x => new { x.VenueId, x.Id });
    b.HasIndex(x => new { x.VenueId, x.PlanId, x.Version }).IsUnique();
    b.Property(x => x.ObjectsJson).HasColumnType("jsonb");
    b.HasMany<TableSession>().WithOne().HasForeignKey(x => new { x.VenueId, x.PlanRevisionId })
      .HasPrincipalKey(x => new { x.VenueId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    b.HasMany<VenueBookingNight>().WithOne().HasForeignKey(x => new { x.VenueId, x.PlanRevisionId })
      .HasPrincipalKey(x => new { x.VenueId, x.Id }).OnDelete(DeleteBehavior.Restrict);
  }

  public void Configure(EntityTypeBuilder<VenueBookingRules> b)
  {
    b.ToTable("venue_booking_settings");
    b.HasKey(x => x.VenueId);
    b.Property(x => x.SettingsJson).HasColumnType("jsonb");
    b.Property(x => x.Version).IsConcurrencyToken();
  }

  public void Configure(EntityTypeBuilder<BookingDateOverride> b)
  {
    b.ToTable("booking_date_exceptions");
    b.HasKey(x => new { x.VenueId, x.ServiceDate });
    b.Property(x => x.DetailsJson).HasColumnType("jsonb");
    b.Property(x => x.Version).IsConcurrencyToken();
  }

  public void Configure(EntityTypeBuilder<VenueBookingNight> b)
  {
    b.ToTable("booking_nights");
    b.HasKey(x => new { x.VenueId, x.ServiceDate });
    b.Property(x => x.Version).IsConcurrencyToken();
  }

  public void Configure(EntityTypeBuilder<InventoryGenerationReceipt> b)
  {
    b.ToTable("inventory_generation_receipts");
    b.HasKey(x => new { x.ActorId, x.RequestKey });
    b.Property(x => x.ResultJson).HasColumnType("jsonb");
  }
}
