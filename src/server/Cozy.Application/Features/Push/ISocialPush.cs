namespace Cozy.Application.Features.Push;

public enum PushOutcome { Accepted, Expired, Retry, Unconfigured, Terminal, Suppressed }
public sealed record PushRecipient(Guid InstallationId, long Revision, string Platform, string Token);
public sealed class PreparedPushSubmission(
  Func<CancellationToken, Task<PushOutcome>> submit, IDisposable? resource = null) : IDisposable
{
  // Submission must start synchronously; credentials, keys and payloads are prepared beforehand.
  public Task<PushOutcome> SubmitAsync(CancellationToken ct) => submit(ct);
  public void Dispose() => resource?.Dispose();
  public static PreparedPushSubmission Result(PushOutcome outcome) => new(_ => Task.FromResult(outcome));
}
public sealed class PushProviderException(PushOutcome outcome) : Exception("Push provider preparation failed.")
{
  public PushOutcome Outcome { get; } = outcome;
}
public interface IPushProvider
{
  Task<PreparedPushSubmission> PrepareAsync(PushRecipient recipient, CancellationToken ct);
}
public interface ISocialPush
{
  Task QueueAsync(Guid room, long sequence, Guid[] users, CancellationToken ct);
  Task<int> DispatchAsync(CancellationToken ct);
}
