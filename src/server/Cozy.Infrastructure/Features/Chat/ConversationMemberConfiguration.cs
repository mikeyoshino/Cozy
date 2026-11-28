namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Domain.Features.Chat;

public sealed class ConversationMemberConfiguration : IEntityTypeConfiguration<ConversationMember>
{
  public void Configure(EntityTypeBuilder<ConversationMember> builder)
  {
    builder.ToTable("conversation_members", table => table.HasCheckConstraint("ck_conversation_members_sequences",
      "joined_at_sequence >= 0 AND read_sequence >= joined_at_sequence AND generation > 0"));
    builder.HasKey(member => new { member.ConversationId, member.UserId });
    builder.Property(member => member.UserId).HasConversion(id => id.Value, value => new UserId(value));
    builder.HasIndex(member => new { member.UserId, member.Active, member.ConversationId });
    builder.HasIndex(member => new { member.ConversationId, member.Active, member.UserId });
    builder.HasOne<Conversation>().WithMany().HasForeignKey(member => member.ConversationId).OnDelete(DeleteBehavior.Cascade);
    builder.HasOne<User>().WithMany().HasForeignKey(member => member.UserId).OnDelete(DeleteBehavior.Restrict);
  }
}
