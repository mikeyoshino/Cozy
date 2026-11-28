namespace Cozy.Domain.Features.Identity;

using Cozy.Domain.Common;

public readonly record struct UserId(Guid Value);

public enum UserRole
{
  User = 0,
  Store = 1,
  Admin = 2
}

public sealed class User : AggregateRoot<UserId>
{
  private User() : base(default)
  {
    DisplayName = "";
  }

  private User(UserId id, string? phoneNumber, string displayName, UserRole role) : base(id)
  {
    PhoneNumber = phoneNumber;
    DisplayName = displayName;
    Role = role;
  }

  public string? PhoneNumber { get; private set; }

  public string? Email { get; private set; }

  public string? NormalizedEmail { get; private set; }

  public string? PasswordHash { get; private set; }

  public string DisplayName { get; private set; }

  public UserRole Role { get; private set; }

  public bool IsVerified { get; private set; }
  public bool SocialRestricted { get; private set; }
  public void RestrictSocial() => SocialRestricted = true;

  public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

  public static User Register(string phoneNumber, string displayName, UserRole role = UserRole.User) =>
    new(
      new UserId(Guid.NewGuid()),
      NormalizePhone(phoneNumber),
      Guard.NotEmpty(displayName, nameof(displayName)).Trim(),
      role);

  public void Verify() => IsVerified = true;

  public static User RegisterEmail(string email, string encodedHash, string displayName) =>
    new(new UserId(Guid.NewGuid()), null, Guard.NotEmpty(displayName, nameof(displayName)).Trim(), UserRole.User)
    {
      Email = Guard.NotEmpty(email, nameof(email)).Trim(),
      NormalizedEmail = NormalizeEmail(email),
      PasswordHash = Guard.NotEmpty(encodedHash, nameof(encodedHash))
    };

  public static string NormalizeEmail(string email) => Guard.NotEmpty(email, nameof(email)).Trim().ToUpperInvariant();

  public void ReplacePasswordHash(string encodedHash) =>
    PasswordHash = Guard.NotEmpty(encodedHash, nameof(encodedHash));

  public void Rename(string displayName) => DisplayName = Guard.NotEmpty(displayName, nameof(displayName)).Trim();

  private static string NormalizePhone(string phoneNumber)
  {
    var normalized = Guard.NotEmpty(phoneNumber, nameof(phoneNumber)).Trim();
    return normalized.Length < 9
      ? throw new DomainException("phone_invalid", "phone number must have at least 9 characters")
      : normalized;
  }
}
