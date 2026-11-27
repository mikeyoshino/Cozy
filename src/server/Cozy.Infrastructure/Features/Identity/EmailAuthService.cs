namespace Cozy.Infrastructure.Features.Identity;

using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Infrastructure.Persistence;
using Npgsql;

public sealed class EmailAuthService(CozyDbContext db, IUserPasswordHasher hasher, AuthTransactionLocks locks,
  ITokenService tokens) : IEmailAuthService
{
  public async Task<Result<AuthSessionResponse>> RegisterAsync(RegisterEmailCommand command, CancellationToken ct)
  {
    if (!new RegisterEmailValidator().Validate(command).IsValid)
      return ApiError.From(CommonErrorCode.ValidationFailed);
    var normalized = User.NormalizeEmail(command.Email);
    try
    {
      return await AuthTransactions.ExecuteAsync<Result<AuthSessionResponse>>(db, locks, "email:" + normalized, async () =>
      {
        var users = db.Repository<User>();
        if (await users.FindAsync(user => user.NormalizedEmail == normalized, ct) is not null)
          return ApiError.From(IdentityErrorCode.DuplicateIdentity);
        var user = User.RegisterEmail(command.Email, hasher.Hash(command.Password), "Cozy member");
        users.Add(user);
        await db.SaveChangesAsync(ct);
        return AuthSessions.Create(user, tokens);
      }, ct);
    }
    catch (DbUpdateException exception) when (exception.InnerException is PostgresException
      { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_users_normalized_email" })
    {
      return ApiError.From(IdentityErrorCode.DuplicateIdentity);
    }
  }

  public async Task<Result<AuthSessionResponse>> LoginAsync(LoginEmailCommand command, CancellationToken ct)
  {
    if (!new LoginEmailValidator().Validate(command).IsValid)
      return ApiError.From(CommonErrorCode.ValidationFailed);
    var normalized = User.NormalizeEmail(command.Email);
    return await AuthTransactions.ExecuteAsync<Result<AuthSessionResponse>>(db, locks, "email:" + normalized, async () =>
    {
      var user = await db.Repository<User>().FindAsync(user => user.NormalizedEmail == normalized, ct);
      var check = hasher.Verify(user?.PasswordHash ?? hasher.DummyHash, command.Password);
      if (user?.PasswordHash is null || check == PasswordCheck.Failed)
        return ApiError.From(IdentityErrorCode.InvalidCredentials);
      if (user.Role == UserRole.Admin) return ApiError.From(CommonErrorCode.Forbidden);
      if (check == PasswordCheck.NeedsRehash)
      {
        user.ReplacePasswordHash(hasher.Hash(command.Password));
        await db.SaveChangesAsync(ct);
      }
      return AuthSessions.Create(user, tokens);
    }, ct);
  }
}
