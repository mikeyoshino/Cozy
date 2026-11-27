namespace Cozy.Api.UnitTests.Features.Identity;

using Cozy.Application.Abstractions;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity;
using Cozy.Domain.Features.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

public sealed class EmailAuthPostgresTests
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  [Fact]
  public async Task Concurrent_case_insensitive_registrations_create_exactly_one_account()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var first = test.Open();
    await using var second = test.Open();
    var results = await Task.WhenAll(
      test.Email(first).RegisterAsync(new(" Member@Example.com ", "long password😀"), Ct),
      test.Email(second).RegisterAsync(new("member@example.com", "different password"), Ct));
    Assert.Single(results, r => r.IsSuccess);
    Assert.Equal(ApiError.From(IdentityErrorCode.DuplicateIdentity), Assert.Single(results, r => !r.IsSuccess).Error);
    await using var observer = test.Open();
    var user = Assert.Single(await observer.Users.ToListAsync(Ct));
    Assert.Null(user.PhoneNumber);
    Assert.Equal("MEMBER@EXAMPLE.COM", user.NormalizedEmail);
    Assert.Equal("Cozy member", user.DisplayName);
    Assert.False(user.IsVerified);
    Assert.Equal("User", results.Single(r => r.IsSuccess).Value!.User.Role);
  }

  [Fact]
  public async Task Unknown_and_wrong_password_have_identical_error_and_both_verify_a_real_hash()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    var spy = new CheckingHasher(test.Hasher);
    var auth = test.Email(db, spy);
    Assert.True((await auth.RegisterAsync(new("member@example.com", "  long password  "), Ct)).IsSuccess);
    var wrong = await auth.LoginAsync(new("member@example.com", "long password"), Ct);
    var unknown = await auth.LoginAsync(new("missing@example.com", "long password"), Ct);
    Assert.Equal(ApiError.From(IdentityErrorCode.InvalidCredentials), wrong.Error);
    Assert.Equal(wrong.Error, unknown.Error);
    Assert.Equal(2, spy.Checked.Count);
    Assert.Equal(spy.DummyHash, spy.Checked[1]);
    Assert.True((await auth.LoginAsync(new(" MEMBER@example.com ", "  long password  "), Ct)).IsSuccess);
  }

  [Fact]
  public async Task Older_short_password_is_accepted_and_rehashed_without_changing_account()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    var oldHasher = new PasswordHasher<object>(Options.Create(new PasswordHasherOptions { IterationCount = 10000 }));
    var user = User.RegisterEmail("old@example.com", oldHasher.HashPassword(new object(), "old"), "Existing member");
    var oldHash = user.PasswordHash;
    db.Users.Add(user);
    await db.SaveChangesAsync(Ct);
    var result = await test.Email(db).LoginAsync(new("OLD@example.com", "old"), Ct);
    Assert.True(result.IsSuccess);
    Assert.Equal(user.Id.Value, result.Value!.User.Id);
    await using var observer = test.Open();
    var saved = await observer.Users.SingleAsync(Ct);
    Assert.NotEqual(oldHash, saved.PasswordHash);
    Assert.Equal(PasswordCheck.Success, test.Hasher.Verify(saved.PasswordHash!, "old"));
    Assert.False(saved.IsVerified);
  }

  [Fact]
  public async Task Customer_email_cannot_authenticate_platform_administrator()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    var admin = User.Register("+66812345678", "Administrator", UserRole.Admin);
    db.Users.Add(admin);
    await db.SaveChangesAsync(Ct);
    var hash = test.Hasher.Hash("long admin password");
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE users SET email = 'admin@example.com', normalized_email = 'ADMIN@EXAMPLE.COM', password_hash = {hash} WHERE id = {admin.Id.Value}", Ct);
    var result = await test.Email(db).LoginAsync(new("admin@example.com", "long admin password"), Ct);
    Assert.Equal(ApiError.From(CommonErrorCode.Forbidden), result.Error);
  }

  private sealed class CheckingHasher(IUserPasswordHasher inner) : IUserPasswordHasher
  {
    public List<string> Checked { get; } = [];
    public string DummyHash => inner.DummyHash;
    public string Hash(string password) => inner.Hash(password);
    public PasswordCheck Verify(string encodedHash, string password)
    {
      Checked.Add(encodedHash);
      return inner.Verify(encodedHash, password);
    }
  }
}
