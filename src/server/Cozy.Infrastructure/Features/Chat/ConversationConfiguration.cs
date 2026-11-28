namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Domain.Features.Chat;

public sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
  public void Configure(EntityTypeBuilder<Conversation> builder)
  {
    builder.ToTable("conversations", table =>
    {
      table.HasCheckConstraint("ck_conversations_shape",
        "(kind = 0 AND direct_low_user_id IS NOT NULL AND direct_high_user_id IS NOT NULL AND direct_low_user_id < direct_high_user_id AND party_id IS NULL) OR " +
        "(kind = 1 AND direct_low_user_id IS NULL AND direct_high_user_id IS NULL AND initiator_id IS NULL AND party_id IS NOT NULL)");
      table.HasCheckConstraint("ck_conversations_consent",
        "(kind = 1) OR (consent = 0 AND initiator_id IS NULL) OR " +
        "(consent IN (1, 2) AND initiator_id IS NOT NULL AND (initiator_id = direct_low_user_id OR initiator_id = direct_high_user_id))");
      table.HasCheckConstraint("ck_conversations_sequences", "last_sequence >= 0 AND version >= 0");
    });
    builder.HasKey(room => room.Id);
    builder.Property(room => room.DirectLowUserId).HasConversion(id => id!.Value.Value, value => new UserId(value));
    builder.Property(room => room.DirectHighUserId).HasConversion(id => id!.Value.Value, value => new UserId(value));
    builder.Property(room => room.InitiatorId).HasConversion(id => id!.Value.Value, value => new UserId(value));
    builder.Property(room => room.Version).IsConcurrencyToken();
    builder.HasIndex(room => new { room.DirectLowUserId, room.DirectHighUserId }).IsUnique().HasFilter("kind = 0");
    builder.HasIndex(room => room.PartyId).IsUnique().HasFilter("kind = 1");
    builder.HasOne<User>().WithMany().HasForeignKey(room => room.DirectLowUserId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<User>().WithMany().HasForeignKey(room => room.DirectHighUserId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<User>().WithMany().HasForeignKey(room => room.InitiatorId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<Cozy.Domain.Features.Parties.Party>().WithMany().HasForeignKey(room => room.PartyId).OnDelete(DeleteBehavior.Restrict);
  }
}
