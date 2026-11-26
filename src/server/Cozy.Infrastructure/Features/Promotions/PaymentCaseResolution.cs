namespace Cozy.Infrastructure.Features.Promotions;

using Cozy.Domain.Features.Promotions;

public sealed class PaymentCaseResolution
{
  public required string ReceiptId { get; init; }
  public Guid VenueId { get; init; }
  public Guid ActorId { get; init; }
  public Guid RequestKey { get; init; }
  public required string Disposition { get; init; }
  public required string EvidenceRef { get; init; }
  public required string Note { get; init; }
  public DateTimeOffset ResolvedAt { get; init; }
}

internal sealed class PaymentCaseResolutionConfiguration : IEntityTypeConfiguration<PaymentCaseResolution>
{
  public void Configure(EntityTypeBuilder<PaymentCaseResolution> builder)
  {
    builder.ToTable("payment_case_resolutions");
    builder.HasKey(x => x.ReceiptId);
    builder.HasOne<ProviderReceipt>().WithOne().HasForeignKey<PaymentCaseResolution>(x => x.ReceiptId);
    builder.HasIndex(x => new { x.ActorId, x.RequestKey }).IsUnique();
  }
}
