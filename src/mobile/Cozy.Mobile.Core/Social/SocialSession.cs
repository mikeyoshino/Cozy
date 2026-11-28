namespace Cozy.Mobile.Core.Social;

using Cozy.Contracts.Features.Chat;
using Cozy.Mobile.Core.Auth;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;

public sealed class SocialSession(IAuthStore auth, Uri baseUri, ILogger<SocialSession> logger) : IDisposable
{
  private readonly object _gate = new();
  private CancellationTokenSource? _lifetime;
  private string? _token;
  private long _generation;
  private bool _disposed;
  public Guid AccountId { get; private set; }
  public long Generation => Interlocked.Read(ref _generation);
  public CancellationToken Lifetime { get { lock (_gate) return _lifetime?.Token ?? new CancellationToken(true); } }
  private string _stateKey = "social.session.signed_out";
  public string State => SocialText.Get(_stateKey);
  public bool Foreground { get; private set; } = true;
  public event Action<SocialInvalidation?>? Changed;
  public event Action? StateChanged;

  public void Activate(Guid account, string token)
  {
    lock (_gate)
    {
      if (_disposed || account == Guid.Empty || string.IsNullOrWhiteSpace(token)) return;
      if (AccountId == account && _token == token && _lifetime is not null) return;
      StopCore();
      AccountId = account;
      _token = token;
      _lifetime = new CancellationTokenSource();
      auth.Changed -= AuthChanged;
      auth.Changed += AuthChanged;
      var generation = Generation;
      _ = Listen(token, generation, _lifetime.Token);
    }
  }
  public bool Current(long generation) => !_disposed && generation == Generation && !Lifetime.IsCancellationRequested;
  public void SetForeground(bool value) { Foreground = value; StateChanged?.Invoke(); }
  public void Stop() { lock (_gate) StopCore(); StateChanged?.Invoke(); Changed?.Invoke(null); }
  private void StopCore()
  {
    Interlocked.Increment(ref _generation);
    _lifetime?.Cancel();
    _lifetime?.Dispose();
    _lifetime = null;
    AccountId = Guid.Empty;
    _token = null;
    _stateKey = "social.session.signed_out";
  }
  private async void AuthChanged(object? sender, EventArgs args)
  {
    Stop();
    try { _ = await auth.GetTokenAsync(); }
    catch (AuthStoreException) { logger.LogWarning("Social session storage unavailable"); }
  }
  private async Task Listen(string token, long generation, CancellationToken ct)
  {
    var delay = 1;
    while (!ct.IsCancellationRequested)
    {
      try
      {
        _stateKey = "social.session.connecting"; StateChanged?.Invoke();
        await using var connection = new HubConnectionBuilder().WithUrl(new Uri(baseUri, SocialRealtimeEvents.Route),
          options => options.AccessTokenProvider = () => Task.FromResult<string?>(token)).Build();
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<SocialInvalidation>(SocialRealtimeEvents.Changed, change =>
        {
          if (Current(generation)) Changed?.Invoke(change);
        });
        connection.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };
        await connection.StartAsync(ct);
        if (!Current(generation)) return;
        delay = 1;
        _stateKey = "social.session.connected"; StateChanged?.Invoke();
        Changed?.Invoke(null);
        await closed.Task.WaitAsync(ct);
      }
      catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
      catch (Exception) when (!ct.IsCancellationRequested)
      {
        if (!Current(generation)) return;
        _stateKey = "social.session.reconnecting"; StateChanged?.Invoke();
        logger.LogDebug("Social transport disconnected; authoritative HTTP catchup will follow reconnect");
      }
      try { await Task.Delay(TimeSpan.FromSeconds(delay + Random.Shared.NextDouble()), ct); }
      catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
      delay = Math.Min(delay * 2, 30);
    }
  }
  public void Dispose()
  {
    _disposed = true;
    auth.Changed -= AuthChanged;
    Stop();
    Changed = null;
    StateChanged = null;
  }
}
