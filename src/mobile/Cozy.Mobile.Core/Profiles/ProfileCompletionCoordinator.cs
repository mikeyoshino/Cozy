namespace Cozy.Mobile.Core.Profiles;

using Cozy.Contracts.Features.Profiles;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;

public enum ProfileCompletionState { Complete, Required, RetryRequired, Superseded }

public sealed record ProfileCompletionResult(ProfileCompletionState State, OwnProfileDto? Profile = null, string? Error = null);

public sealed class ProfileCompletionCoordinator : IDisposable
{
  private readonly IProfilesApi _api;
  private readonly ProfileAccountScope _scope;

  public ProfileCompletionCoordinator(IProfilesApi api, IAuthStore store)
  {
    _api = api;
    _scope = new(store);
  }

  public async Task<ProfileCompletionResult> CheckAsync(
    string expectedToken, long generation, Func<long, bool> isCurrentGeneration, CancellationToken cancellationToken = default)
  {
    var request = _scope.Begin(cancellationToken);
    try
    {
      if (!isCurrentGeneration(generation) || !await _scope.CaptureTokenAsync(request, expectedToken))
        return new(ProfileCompletionState.Superseded);
      var response = await _api.GetOwnProfileAsync(request.CancellationToken);
      if (!isCurrentGeneration(generation) || !await _scope.IsCurrentAsync(request))
        return new(ProfileCompletionState.Superseded);
      if (response.Success && response.Data is { } profile)
        return new(RequiresCompletion(profile) ? ProfileCompletionState.Required : ProfileCompletionState.Complete, profile);
      return new(ProfileCompletionState.RetryRequired, Error: ProfileText.Get("profile.error.load"));
    }
    catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
    {
      return new(ProfileCompletionState.Superseded);
    }
    catch (HttpRequestException)
    {
      return ExpectedFailure(request, generation, isCurrentGeneration, "profile.error.network");
    }
    catch (OperationCanceledException)
    {
      return ExpectedFailure(request, generation, isCurrentGeneration, "profile.error.timeout");
    }
    catch (AuthStoreException)
    {
      return ExpectedFailure(request, generation, isCurrentGeneration, "profile.error.storage");
    }
  }

  private ProfileCompletionResult ExpectedFailure(
    ProfileAccountRequest request, long generation, Func<long, bool> isCurrentGeneration, string messageKey) =>
    !isCurrentGeneration(generation) || !_scope.IsCurrent(request)
      ? new(ProfileCompletionState.Superseded)
      : new(ProfileCompletionState.RetryRequired, Error: ProfileText.Get(messageKey));

  public static bool RequiresCompletion(OwnProfileDto profile) => profile.NeedsPreferences || profile.NeedsBirthDate;
  public static string? RemainingRequirement(OwnProfileDto profile) =>
    RemainingRequirement(profile.NeedsPreferences, profile.NeedsBirthDate);

  public static string? RemainingRequirement(bool needsPreferences, bool needsBirthDate) =>
    (needsPreferences, needsBirthDate) switch
    {
      (true, true) => ProfileText.Get("profile.completion.required.both"),
      (true, false) => ProfileText.Get("profile.completion.required.preferences"),
      (false, true) => ProfileText.Get("profile.completion.required.birth_date"),
      _ => null
    };
  public void CancelPendingWork() => _scope.Cancel();
  public void Dispose() => _scope.Dispose();
}
