namespace Cozy.Infrastructure.Persistence.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
  public void Configure(EntityTypeBuilder<User> builder)
  {
    builder.HasKey(user => user.Id);
    builder.Property(user => user.Id).HasConversion(id => id.Value, value => new UserId(value));
    builder.Property(user => user.PhoneNumber).HasMaxLength(32).IsRequired();
    builder.Property(user => user.DisplayName).HasMaxLength(120).IsRequired();
    builder.HasIndex(user => user.PhoneNumber).IsUnique();
  }
}
