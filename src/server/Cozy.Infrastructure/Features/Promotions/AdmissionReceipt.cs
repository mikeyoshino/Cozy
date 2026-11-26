namespace Cozy.Infrastructure.Features.Promotions;

public sealed class AdmissionReceipt
{
  public Guid ActorId { get; init; }
  public required string Operation { get; init; }
  public Guid RequestKey { get; init; }
  public Guid VenueId { get; init; }
  public Guid TargetId { get; init; }
  public DateOnly ServiceDate { get; init; }
  public DateTimeOffset ArrivedAt { get; init; }
}

internal sealed class AdmissionReceiptConfiguration : IEntityTypeConfiguration<AdmissionReceipt>
{
  public void Configure(EntityTypeBuilder<AdmissionReceipt> b)
  {
    b.ToTable("booking_admission_receipts");
    b.HasKey(x => new { x.ActorId, x.Operation, x.RequestKey });
    b.Property(x => x.Operation).HasMaxLength(24);
  }
}
