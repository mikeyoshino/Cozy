namespace Cozy.Api.UnitTests.Features.Identity;
using System.Linq.Expressions;
using System.Security.Cryptography;
using Cozy.Api.Features.Identity;
using Cozy.Api.Identity;
using Cozy.Application.Abstractions;
using Cozy.Application.Features.Identity.VerifyOtp;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Domain.Features.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class PlatformAdminAuthTests
{
  [Fact]
  public async Task Admin_cannot_use_unverified_customer_otp()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    var user = User.Register("+66812345678", "Administrator", UserRole.Admin);
    db.Users.Add(user);
    await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    var authentication = test.Otp(db);
    var request = await authentication.RequestAsync(new(user.PhoneNumber!, "login"), TestContext.Current.CancellationToken);
    var result = await new VerifyOtpHandler(authentication).Handle(new VerifyOtpCommand(request.Value!.ChallengeId, "123456"), TestContext.Current.CancellationToken);
    Assert.False(result.IsSuccess);
    Assert.Equal(Cozy.Contracts.Common.ApiError.From(Cozy.Contracts.Common.CommonErrorCode.Forbidden), result.Error);
  }

  [Theory]
  [InlineData(UserRole.Admin, "correct-password", true, true)]
  [InlineData(UserRole.Admin, "wrong-password", true, false)]
  [InlineData(UserRole.Admin, "correct-password", false, false)]
  [InlineData(UserRole.Store, "correct-password", true, false)]
  [InlineData(UserRole.User, "correct-password", true, false)]
  public async Task Only_provisioned_admin_with_matching_password_can_login(UserRole role, string password, bool provisioned, bool accepted)
  {
    var user = User.Register("+66812345678", "Account", role);
    var salt = RandomNumberGenerator.GetBytes(16);
    var hash = Rfc2898DeriveBytes.Pbkdf2("correct-password", salt, 210000, HashAlgorithmName.SHA256, 32);
    var values = new Dictionary<string, string?>();
    if (provisioned)
    {
      values["PlatformAdmin:Credentials:0:UserId"] = user.Id.Value.ToString();
      values["PlatformAdmin:Credentials:0:PasswordHash"] = $"210000.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    var controller = new PlatformAdminAuthController(new PlatformAdminLogin(new Users(user), new Tokens(), config));
    var result = await controller.Login(new(user.PhoneNumber!, password), TestContext.Current.CancellationToken);
    if (accepted)
    {
      Assert.IsType<OkObjectResult>(result);
    }
    else
    {
      Assert.IsType<UnauthorizedObjectResult>(result);
    }
  }

  private sealed class Tokens : ITokenService
  {
    public string CreateAccessToken(User user)
    {
      return "test-token";
    }

    public string CreateRefreshToken()
    {
      return "test-refresh";
    }
  }

  private sealed class Users(User user) : IRepository<User>
  {
    public IQueryable<User> Query()
    {
      return new[]
      {
        user
      }.AsQueryable();
    }

    public Task<User?> FindAsync(Expression<Func<User, bool>> predicate, CancellationToken cancellationToken = default)
    {
      return Task.FromResult(Query().FirstOrDefault(predicate));
    }

    public ValueTask<User?> FindByKeyAsync(object? [] key, CancellationToken cancellationToken = default)
    {
      return ValueTask.FromResult<User?>(user);
    }

    public Task<List<User>> ListAsync(Expression<Func<User, bool>> predicate, CancellationToken cancellationToken = default)
    {
      return Task.FromResult(Query().Where(predicate).ToList());
    }

    public void Add(User entity)
    {
      throw new NotSupportedException();
    }

    public void AddRange(params User[] entities)
    {
      throw new NotSupportedException();
    }

    public void Remove(User entity)
    {
      throw new NotSupportedException();
    }
  }
}
