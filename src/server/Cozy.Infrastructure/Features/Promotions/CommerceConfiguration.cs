namespace Cozy.Infrastructure.Features.Promotions;

using Cozy.Domain.Features.Promotions;

public sealed class TableSessionConfiguration : IEntityTypeConfiguration<TableSession>
{
  public void Configure(EntityTypeBuilder<TableSession> b)
  {
    b.ToTable("table_sessions");
    b.Property(x => x.Price).HasPrecision(12, 2);
    b.Property(x => x.Version).IsConcurrencyToken();
    b.HasIndex(x => new { x.VenueId, x.TableCode, x.StartsAt }).IsUnique();
    b.HasIndex(x => new { x.VenueId, x.PhysicalTableId, x.ServiceDate }).IsUnique();
    b.HasIndex(x => new { x.VenueId, x.ServiceDate });
    b.Property(x => x.Deposit).HasPrecision(12, 2);
  }
}

public sealed class PromotionTemplateConfiguration : IEntityTypeConfiguration<PromotionTemplate>
{
  public void Configure(EntityTypeBuilder<PromotionTemplate> b)
  {
    b.ToTable("promotion_templates");
    b.Property(x => x.TermsJson).HasColumnType("jsonb");
    b.Property(x => x.Version).IsConcurrencyToken();
    b.HasIndex(x => x.VenueId);
  }
}

public sealed class ApprovedCampaignConfiguration : IEntityTypeConfiguration<ApprovedCampaign>
{
  public void Configure(EntityTypeBuilder<ApprovedCampaign> b)
  {
    b.ToTable("approved_campaigns");
    b.HasIndex(x => x.VenueId);
  }
}

public sealed class LiveOfferConfiguration : IEntityTypeConfiguration<LiveOffer>
{
  public void Configure(EntityTypeBuilder<LiveOffer> b)
  {
    b.ToTable("live_offers");
    b.Property(x => x.TermsJson).HasColumnType("jsonb");
    b.HasOne<PromotionTemplate>().WithMany().HasForeignKey(x => x.PromotionId);
    b.Property(x => x.Version).IsConcurrencyToken();
    b.HasIndex(x => new { x.VenueId, x.EndsAt });
  }
}

public sealed class CommerceReceiptConfiguration : IEntityTypeConfiguration<CommerceReceipt>
{
  public void Configure(EntityTypeBuilder<CommerceReceipt> b)
  {
    b.ToTable("commerce_receipts");
    b.HasIndex(x => new { x.ActorId, x.RequestKey }).IsUnique();
    b.HasOne<LiveOffer>().WithMany().HasForeignKey(x => x.OfferId);
  }
}

public sealed class PromotionReservationConfiguration : IEntityTypeConfiguration<PromotionReservation>
{
  public void Configure(EntityTypeBuilder<PromotionReservation> b)
  {
    b.ToTable("promotion_reservations");
    b.Property(x => x.Status).HasConversion<string>();
    b.Property(x => x.Price).HasPrecision(14, 2);
    b.Property(x => x.OriginalPrice).HasPrecision(14, 2);
    b.Property(x => x.PaidAmount).HasPrecision(14, 2);
    b.Property(x => x.MoneyJson).HasColumnType("jsonb");
    b.HasIndex(x => x.Reference).IsUnique();
    b.HasIndex(x => new { x.UserId, x.CreatedAt, x.Id });
    b.HasIndex(x => new { x.VenueId, x.ServiceDate, x.ArrivalAt, x.Id });
    b.HasOne<LiveOffer>().WithMany().HasForeignKey(x => x.DealId);
    b.HasOne<TableSession>().WithMany().HasForeignKey(x => x.InventoryId);
    b.HasIndex(x => new { x.UserId, x.RequestKey }).IsUnique();
    b.HasIndex(x => new { x.VenueId, x.Status, x.ExpiresAt });
    b.HasIndex(x => x.InventoryId).IsUnique().HasFilter("inventory_id IS NOT NULL AND status IN ('Held', 'Confirmed')");
  }
}

public sealed class BookingLineConfiguration : IEntityTypeConfiguration<BookingLine>
{
  public void Configure(EntityTypeBuilder<BookingLine> b)
  {
    b.ToTable("booking_lines", t => t.HasCheckConstraint("ck_booking_line_value", "quantity > 0 AND unit_price >= 0"));
    b.Property(x => x.UnitPrice).HasPrecision(14, 2);
    b.HasOne<PromotionReservation>().WithMany().HasForeignKey(x => x.ReservationId);
    b.HasIndex(x => new { x.ReservationId, x.SourceId }).IsUnique();
    b.HasIndex(x => x.OrderId).IsUnique();
  }
}

public sealed class BookingPaymentAttemptConfiguration : IEntityTypeConfiguration<BookingPaymentAttempt>
{
  public void Configure(EntityTypeBuilder<BookingPaymentAttempt> b)
  {
    b.ToTable("booking_payment_attempts");
    b.Property(x => x.Id).ValueGeneratedNever();
    b.Property(x => x.ExpectedAmount).HasPrecision(14, 2);
    b.HasOne<PromotionReservation>().WithOne().HasForeignKey<BookingPaymentAttempt>(x => x.Id);
  }
}

public sealed class BookingBenefitConfiguration : IEntityTypeConfiguration<BookingBenefit>
{
  public void Configure(EntityTypeBuilder<BookingBenefit> b)
  {
    b.ToTable("booking_benefits");
    b.Property(x => x.Id).ValueGeneratedNever();
    b.HasOne<PromotionReservation>().WithOne().HasForeignKey<BookingBenefit>(x => x.Id);
    b.HasIndex(x => x.Code).IsUnique();
    b.Property(x => x.Price).HasPrecision(14, 2);
  }
}

public sealed class RedemptionConfiguration : IEntityTypeConfiguration<Redemption>
{
  public void Configure(EntityTypeBuilder<Redemption> b)
  {
    b.ToTable("redemptions");
    b.Property(x => x.Id).ValueGeneratedNever();
    b.HasOne<BookingBenefit>().WithOne().HasForeignKey<Redemption>(x => x.Id);
  }
}

public sealed class ProviderReceiptConfiguration : IEntityTypeConfiguration<ProviderReceipt>
{
  public void Configure(EntityTypeBuilder<ProviderReceipt> b)
  {
    b.ToTable("provider_receipts");
    b.HasOne<PromotionReservation>().WithMany().HasForeignKey(x => x.ReservationId);
    b.HasIndex(x => x.TransactionId);
    b.Property(x => x.Amount).HasPrecision(14, 2);
  }
}

public sealed class DealEngagementConfiguration : IEntityTypeConfiguration<DealEngagement>
{
  public void Configure(EntityTypeBuilder<DealEngagement> b)
  {
    b.ToTable("deal_engagements");
    b.HasOne<LiveOffer>().WithMany().HasForeignKey(x => x.DealId);
    b.HasIndex(x => new { x.DealId, x.Viewer, x.EventId }).IsUnique();
    b.HasIndex(x => new { x.DealId, x.Viewer }).IsUnique().HasFilter("NOT is_click");
  }
}
