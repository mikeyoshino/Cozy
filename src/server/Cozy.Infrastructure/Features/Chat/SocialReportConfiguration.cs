namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Domain.Features.Chat;

public sealed class SocialReportConfiguration : IEntityTypeConfiguration<SocialReport>
{
  public void Configure(EntityTypeBuilder<SocialReport> b)
  {
    b.ToTable("social_reports");
    b.HasKey(x => x.Id);
    b.Property(x => x.ReporterId).HasConversion(x => x.Value, x => new UserId(x));
    b.Property(x => x.TargetUserId).HasConversion(x => x.Value, x => new UserId(x));
    b.Property(x => x.AssignedAdminId).HasConversion(x => x!.Value.Value, x => new UserId(x));
    b.Property(x => x.ReasonCode).HasMaxLength(30);
    b.Property(x => x.Details).HasMaxLength(1000);
    b.Property(x => x.State).HasMaxLength(30);
    b.Property(x => x.Version).IsConcurrencyToken();
    b.HasIndex(x => new { x.State, x.CreatedAt, x.Id });
    b.HasOne<User>().WithMany().HasForeignKey(x => x.ReporterId).OnDelete(DeleteBehavior.Restrict);
    b.HasOne<User>().WithMany().HasForeignKey(x => x.TargetUserId).OnDelete(DeleteBehavior.Restrict);
    b.HasOne<User>().WithMany().HasForeignKey(x => x.AssignedAdminId).OnDelete(DeleteBehavior.Restrict);
    b.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
    b.HasOne<ChatMessage>().WithMany().HasForeignKey(x => new { x.MessageId, x.ConversationId })
      .HasPrincipalKey(x => new { x.Id, x.ConversationId }).OnDelete(DeleteBehavior.Restrict);
  }
}
