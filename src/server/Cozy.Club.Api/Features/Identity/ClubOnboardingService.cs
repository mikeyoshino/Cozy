namespace Cozy.Club.Api.Features.Identity;

using Cozy.Application.Abstractions;
using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Cozy.Domain.Features.Venues;
using Cozy.Infrastructure.Features.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

public sealed class ClubOnboardingService(
  IUnitOfWork unitOfWork, IPasswordHasher<string> passwords, ClubLocalTokens tokens, OnboardingAttempts attempts)
{
  private readonly IRepository<ClubCredential> accounts = unitOfWork.Repository<ClubCredential>();

  public async Task<Result<OnboardingCreated>> RegisterAsync(OnboardingRegistration input, CancellationToken ct)
  {
    var email = input.Email!.Trim();
    var normalized = email.ToUpperInvariant();
    if (!attempts.TryAcquire(normalized))
    {
      return ApiError.From(CommonErrorCode.TooManyRequests);
    }

    var account = new ClubCredential
    {
      Email = email,
      NormalizedEmail = normalized,
      PasswordHash = passwords.HashPassword(normalized, input.Password!)
    };
    var venue = Venue.Register(input.VenueName!, input.VenueType!, input.Address!,
      input.Latitude!.Value, input.Longitude!.Value, account.Id);
    accounts.Add(account);
    unitOfWork.Repository<Venue>().Add(venue);
    try
    {
      // The venue insert trigger creates the default roles and owner membership in this same save.
      await unitOfWork.SaveChangesAsync(ct);
    }
    catch (DbUpdateException ex) when (ex.InnerException is PostgresException
      { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: ClubCredentialConfiguration.EmailIndex })
    {
      return ApiError.From(CommonErrorCode.Conflict, "An account already uses this email address.");
    }

    return new OnboardingCreated(account.Id, venue.Id.Value);
  }

  public async Task<Result<OnboardingSession>> LoginAsync(OnboardingLogin input, CancellationToken ct)
  {
    var normalized = input.Email!.Trim().ToUpperInvariant();
    if (!attempts.TryAcquire(normalized))
    {
      return ApiError.From(CommonErrorCode.TooManyRequests);
    }

    var account = await accounts.FindAsync(account => account.NormalizedEmail == normalized, ct);
    var invalid = ApiError.From(CommonErrorCode.Unauthorized, "The email or password is incorrect.");
    if (account is null)
    {
      // Perform password work for misses as well, so the lookup does not expose known accounts by timing.
      passwords.HashPassword(normalized, input.Password!);
      return invalid;
    }

    var verification = passwords.VerifyHashedPassword(normalized, account.PasswordHash, input.Password!);
    if (verification == PasswordVerificationResult.Failed)
    {
      return invalid;
    }

    if (verification == PasswordVerificationResult.SuccessRehashNeeded)
    {
      account.PasswordHash = passwords.HashPassword(normalized, input.Password!);
      await unitOfWork.SaveChangesAsync(ct);
    }

    return tokens.Issue(account.Id, account.Email);
  }
}
