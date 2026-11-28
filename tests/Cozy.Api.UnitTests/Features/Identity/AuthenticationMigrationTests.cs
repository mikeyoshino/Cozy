namespace Cozy.Api.UnitTests.Features.Identity;

using Cozy.Domain.Features.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

public sealed class AuthenticationMigrationTests
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  [Fact]
  public async Task Migration_preserves_existing_ids_roles_verification_and_timestamps()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    var migrations = db.Database.GetMigrations().ToArray();
    var authenticationIndex = Array.FindIndex(migrations,
      migration => migration.EndsWith("_EmailAndOtpAuthentication", StringComparison.Ordinal));
    Assert.InRange(authenticationIndex, 1, migrations.Length - 1);
    var migrator = db.GetService<IMigrator>();
    await migrator.MigrateAsync(migrations[authenticationIndex - 1], Ct);
    var id = Guid.NewGuid();
    var created = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO users (id, phone_number, display_name, role, is_verified, created_at) VALUES ({id}, '0812345678', 'Legacy owner', 1, true, {created})", Ct);
    await migrator.MigrateAsync(migrations[authenticationIndex], Ct);
    // Read only columns present at this historical authentication migration boundary.
    var user = await db.Users.Select(user => new
      { user.Id, user.PhoneNumber, user.Role, user.IsVerified, user.CreatedAt, user.Email, user.PasswordHash }).SingleAsync(Ct);
    Assert.Equal(id, user.Id.Value);
    Assert.Equal("0812345678", user.PhoneNumber);
    Assert.Equal(UserRole.Store, user.Role);
    Assert.True(user.IsVerified);
    Assert.Equal(created, user.CreatedAt);
    Assert.Null(user.Email);
    Assert.Null(user.PasswordHash);
  }

  [Fact]
  public async Task Database_enforces_unique_contacts_and_required_email_credentials()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    db.Users.Add(User.RegisterEmail("member@example.com", test.Hasher.Hash("long password"), "Member"));
    db.Users.Add(User.Register("0812345678", "Legacy"));
    await db.SaveChangesAsync(Ct);
    db.Users.Add(User.RegisterEmail("MEMBER@example.com", test.Hasher.Hash("long password"), "Duplicate"));
    var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    Assert.Equal("ix_users_normalized_email", Assert.IsType<PostgresException>(duplicate.InnerException).ConstraintName);
    db.ChangeTracker.Clear();
    db.Users.Add(User.Register("0812345678", "Duplicate"));
    var phone = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    Assert.Equal("ix_users_phone_number", Assert.IsType<PostgresException>(phone.InnerException).ConstraintName);
    db.ChangeTracker.Clear();
    var credentials = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
      "UPDATE users SET password_hash = NULL WHERE email IS NOT NULL", Ct));
    Assert.Equal("ck_users_email_credentials", credentials.ConstraintName);
    var contact = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
      "UPDATE users SET phone_number = NULL WHERE email IS NULL", Ct));
    Assert.Equal("ck_users_contact", contact.ConstraintName);
  }

  [Fact]
  public async Task Downgrade_never_fabricates_a_phone_for_email_only_accounts()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    db.Users.Add(User.RegisterEmail("member@example.com", test.Hasher.Hash("long password"), "Member"));
    await db.SaveChangesAsync(Ct);
    var migrations = db.Database.GetMigrations().ToArray();
    var authenticationIndex = Array.FindIndex(migrations,
      migration => migration.EndsWith("_EmailAndOtpAuthentication", StringComparison.Ordinal));
    Assert.InRange(authenticationIndex, 1, migrations.Length - 1);
    await Assert.ThrowsAsync<PostgresException>(() =>
      db.GetService<IMigrator>().MigrateAsync(migrations[authenticationIndex - 1], Ct));
    await using var observer = test.Open();
    var saved = await observer.Users.Select(user => new { user.PhoneNumber, user.Email }).SingleAsync(Ct);
    Assert.Null(saved.PhoneNumber);
    Assert.Equal("member@example.com", saved.Email);
  }
}
