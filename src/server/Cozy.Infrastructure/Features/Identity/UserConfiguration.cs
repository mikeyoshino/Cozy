namespace Cozy.Infrastructure.Features.Identity;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
  public void Configure(EntityTypeBuilder<User> builder)
  {
    builder.HasKey(user => user.Id);
    builder.Property(user => user.Id).HasConversion(id => id.Value, value => new UserId(value));
    builder.Property(user => user.PhoneNumber).HasMaxLength(32);
    builder.Property(user => user.Email).HasMaxLength(320);
    builder.Property(user => user.NormalizedEmail).HasMaxLength(320);
    builder.Property(user => user.PasswordHash).HasMaxLength(1024);
    builder.Property(user => user.DisplayName).HasMaxLength(120).IsRequired();
    builder.HasIndex(user => user.PhoneNumber).IsUnique();
    builder.HasIndex(user => user.NormalizedEmail).IsUnique().HasFilter("normalized_email IS NOT NULL");
    builder.ToTable("users", table =>
    {
      table.HasCheckConstraint("ck_users_contact", "(phone_number IS NOT NULL AND length(btrim(phone_number)) > 0) OR (email IS NOT NULL AND length(btrim(email)) > 0)");
      table.HasCheckConstraint("ck_users_email_credentials",
        "(email IS NULL AND normalized_email IS NULL AND password_hash IS NULL) OR (email IS NOT NULL AND normalized_email IS NOT NULL AND password_hash IS NOT NULL AND length(btrim(normalized_email)) > 0 AND length(btrim(password_hash)) > 0)");
    });
  }
}
