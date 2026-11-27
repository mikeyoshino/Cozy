namespace Cozy.Api.UnitTests.Features.Identity;

using Cozy.Application.Abstractions;
using Cozy.Domain.Features.Identity;
using Cozy.Infrastructure.Features.Identity;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Xunit;

internal sealed class AuthTestDatabase : IAsyncDisposable
{
  private readonly DbContextOptions<CozyDbContext> _options;
  private AuthTestDatabase(DbContextOptions<CozyDbContext> options) => _options = options;
  public IdentityUserPasswordHasher Hasher { get; } = new();
  public TestClock Clock { get; } = new();
  public CozyDbContext Open() => new(_options);
  public string ConnectionString
  {
    get
    {
      using var db = Open();
      return db.Database.GetConnectionString()!;
    }
  }

  public static async Task<AuthTestDatabase> CreateAsync(params IInterceptor[] interceptors)
  {
    var connection = Environment.GetEnvironmentVariable("COZY_TEST_POSTGRES");
    Assert.False(string.IsNullOrWhiteSpace(connection), "COZY_TEST_POSTGRES must supply an isolated PostgreSQL login with CREATEDB.");
    var settings = new NpgsqlConnectionStringBuilder(connection) { Database = $"cozy_auth_test_{Guid.NewGuid():N}" };
    var test = new AuthTestDatabase(new DbContextOptionsBuilder<CozyDbContext>()
      .UseNpgsql(settings.ConnectionString, pg => pg.EnableRetryOnFailure()).AddInterceptors(interceptors).Options);
    await using var db = test.Open();
    await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
    return test;
  }

  public EmailAuthService Email(CozyDbContext db, IUserPasswordHasher? hasher = null) =>
    new(db, hasher ?? Hasher, new AuthTransactionLocks(db), new TestTokens());

  public OtpAuthService Otp(CozyDbContext db, IOtpDelivery? delivery = null) =>
    new(db, new AuthTransactionLocks(db), new OtpCodeVerifier(Hasher),
      delivery ?? OtpDeliverySelection.Create("Development", "DevelopmentMock"), new TestTokens(), Clock);

  public async ValueTask DisposeAsync()
  {
    await using var db = Open();
    await db.Database.EnsureDeletedAsync(CancellationToken.None);
  }
}

internal sealed class TestClock : TimeProvider
{
  public DateTimeOffset Now { get; set; } = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
  public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class TestTokens : ITokenService
{
  public string CreateAccessToken(User user) => $"token:{user.Id.Value}:{user.Role}";
  public string CreateRefreshToken() => "refresh";
}
