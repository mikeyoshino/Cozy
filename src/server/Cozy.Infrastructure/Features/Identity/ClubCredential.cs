namespace Cozy.Infrastructure.Features.Identity;

public sealed class ClubCredential
{
  public Guid Id { get; init; } = Guid.NewGuid();
  public required string Email { get; init; }
  public required string NormalizedEmail { get; init; }
  public required string PasswordHash { get; set; }
}

public sealed class ClubCredentialConfiguration : IEntityTypeConfiguration<ClubCredential>
{
  public const string EmailIndex = "ix_club_credentials_normalized_email";

  public void Configure(EntityTypeBuilder<ClubCredential> builder)
  {
    builder.ToTable("club_credentials");
    builder.HasKey(account => account.Id);
    builder.Property(account => account.Email).HasMaxLength(254);
    builder.Property(account => account.NormalizedEmail).HasMaxLength(254);
    builder.HasIndex(account => account.NormalizedEmail).IsUnique().HasDatabaseName(EmailIndex);
  }
}
