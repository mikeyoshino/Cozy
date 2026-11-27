namespace Cozy.Infrastructure.Features.Identity;

public sealed class OtpChallengeConfiguration : IEntityTypeConfiguration<OtpChallenge>
{
  public void Configure(EntityTypeBuilder<OtpChallenge> builder)
  {
    builder.HasKey(challenge => challenge.Id);
    builder.Property(challenge => challenge.PhoneNumber).HasMaxLength(32).IsRequired();
    builder.Property(challenge => challenge.Purpose).HasMaxLength(8).IsRequired();
    builder.Property(challenge => challenge.CodeVerifier).HasMaxLength(1024).IsRequired();
    builder.HasIndex(challenge => new { challenge.PhoneNumber, challenge.CreatedAt });
    builder.ToTable("otp_challenges", table =>
    {
      table.HasCheckConstraint("ck_otp_challenges_purpose", "purpose IN ('login', 'signup')");
      table.HasCheckConstraint("ck_otp_challenges_attempts", "failed_attempts BETWEEN 0 AND 5");
    });
  }
}
