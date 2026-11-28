namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Domain.Features.Chat;

public sealed class ConversationReceiptLeaseConfiguration : IEntityTypeConfiguration<ConversationReceiptLease>
{
  public void Configure(EntityTypeBuilder<ConversationReceiptLease> builder)
  {
    builder.Property(x => x.RecipientCursor).HasConversion(x => x!.Value.Value, x => new UserId(x));
    builder.ToTable("conversation_receipt_leases", table => table.HasCheckConstraint("ck_conversation_receipt_leases_shape",
      "(lease_id IS NULL) = (lease_until IS NULL)"));
    builder.HasKey(lease => lease.ConversationId);
    builder.HasOne<Conversation>().WithOne().HasForeignKey<ConversationReceiptLease>(lease => lease.ConversationId).OnDelete(DeleteBehavior.Cascade);
  }
}
