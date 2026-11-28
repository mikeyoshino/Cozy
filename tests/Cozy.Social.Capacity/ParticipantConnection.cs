namespace Cozy.Social.Capacity;

using System.Threading.Channels;
using Cozy.Api.Identity;
using Cozy.Contracts.Features.Chat;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

public sealed class ParticipantConnection : IAsyncDisposable
{
  private readonly CapacityOptions _options;
  private readonly Participant _participant;
  private readonly int _index;
  private readonly ApiPool _apis;
  private readonly OnlineTracker _online;
  private readonly ReadMarkerBudget _reads;
  private readonly TokenService _tokens;
  private readonly HttpClient _http;
  private readonly DeliveryLedger _ledger;
  private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(
    new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
  private readonly CancellationTokenSource _lifetime = new();
  private readonly SemaphoreSlim _hubGate = new(1, 1);
  private HubConnection? _hub;
  private Task? _listen;
  private Task? _rotate;
  private long _sequence;
  private long _wanted;
  private DateTimeOffset _lastRead;
  private Uri _api;
  public bool Connected => _hub?.State == HubConnectionState.Connected;
  public long AppliedSequence => Volatile.Read(ref _sequence);

  public ParticipantConnection(CapacityOptions options, Participant participant, int index, ApiPool apis,
    OnlineTracker online, ReadMarkerBudget reads, TokenService tokens, HttpClient http, DeliveryLedger ledger)
  {
    _options = options;
    _participant = participant;
    _index = index;
    _apis = apis;
    _online = online;
    _reads = reads;
    _api = apis.Select(index);
    _tokens = tokens;
    _http = http;
    _ledger = ledger;
    _sequence = _wanted = participant.Baseline;
  }

  public async Task StartAsync(CancellationToken ct)
  {
    _hub = CreateHub(_api);
    await _hub.StartAsync(ct);
    _online.Set(_index, true);
    _listen = ListenAsync(_lifetime.Token);
    _rotate = RotateAsync(_lifetime.Token);
    Wake();
  }

  public void Wake() => _wake.Writer.TryWrite(true);

  private HubConnection CreateHub(Uri api)
  {
    var hub = new HubConnectionBuilder().WithUrl(new Uri(api, SocialRealtimeEvents.Route), options =>
    {
      options.Transports = HttpTransportType.WebSockets;
      options.SkipNegotiation = true;
      options.AccessTokenProvider = () => Task.FromResult<string?>(Fixture.AccessToken(_tokens, _participant.UserId));
      options.HttpMessageHandlerFactory = handler =>
      {
        if (handler is HttpClientHandler client) client.UseProxy = false;
        if (handler is SocketsHttpHandler sockets) sockets.UseProxy = false;
        return handler;
      };
      options.WebSocketConfiguration = socket =>
      {
        socket.Proxy = null;
        if (Environment.GetEnvironmentVariable("COZY_SOCIAL_CAPACITY_TLS_SHA256") is { Length: > 0 } certificatePin)
          socket.RemoteCertificateValidationCallback = (_, certificate, _, errors) => CapacityTls.Validate(certificate, errors, certificatePin);
      };
    }).WithAutomaticReconnect([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2),
      TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)]).Build();
    hub.On<SocialInvalidation>(SocialRealtimeEvents.Changed, change =>
    {
      if (!SocialProtocol.MessageInvalidation(change, _participant.ConversationId)) return;
      var current = Volatile.Read(ref _wanted);
      while (change.HighWaterSequence > current)
      {
        var observed = Interlocked.CompareExchange(ref _wanted, change.HighWaterSequence, current);
        if (observed == current) break;
        current = observed;
      }
      Wake();
    });
    hub.Reconnecting += _ =>
    {
      if (ReferenceEquals(_hub, hub)) _online.Set(_index, false);
      return Task.CompletedTask;
    };
    hub.Closed += _ =>
    {
      if (ReferenceEquals(_hub, hub)) _online.Set(_index, false);
      return Task.CompletedTask;
    };
    hub.Reconnected += _ =>
    {
      if (ReferenceEquals(_hub, hub)) _online.Set(_index, true);
      Wake();
      return Task.CompletedTask;
    };
    return hub;
  }

  private async Task ListenAsync(CancellationToken ct)
  {
    try
    {
      while (!ct.IsCancellationRequested)
      {
        using var interval = CancellationTokenSource.CreateLinkedTokenSource(ct);
        interval.CancelAfter(TimeSpan.FromSeconds(10));
        try { await _wake.Reader.ReadAsync(interval.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        try { await CatchUpAsync(ct); }
        catch (Exception error) when (!ct.IsCancellationRequested &&
          error is HttpRequestException or InvalidDataException or OperationCanceledException)
        {
          _ledger.Failure();
          await Task.Delay(TimeSpan.FromSeconds(1), ct);
          Wake();
        }
      }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
  }

  private async Task CatchUpAsync(CancellationToken ct)
  {
    MessagePage page;
    do
    {
      var api = _apis.Select(_index, _api);
      page = await Fixture.CallAsync<MessagePage>(_http, _tokens, _participant.UserId, HttpMethod.Get,
        new(api, $"api/v1/chat/conversations/{_participant.ConversationId}/messages?afterSequence={AppliedSequence}&limit=100"), null, ct);
      foreach (var message in page.Items)
      {
        if (message.ConversationId != _participant.ConversationId || message.Sequence != checked(AppliedSequence + 1))
          throw new InvalidDataException("Authoritative forward history has a gap, duplicate or wrong conversation.");
        _ledger.Observe(message, _participant.UserId);
        Volatile.Write(ref _sequence, message.Sequence);
      }
      if (page.HasMoreAfter && page.Items.Length == 0)
        throw new InvalidDataException("Authoritative history declared a non-progressing continuation.");
    } while (page.HasMoreAfter || (page.Items.Length > 0 && AppliedSequence < Volatile.Read(ref _wanted)));
    if (DateTimeOffset.UtcNow - _lastRead >= TimeSpan.FromSeconds(_options.ReadIntervalSeconds) &&
        AppliedSequence > _participant.Baseline && _reads.TryReserve())
    {
      var receipt = await Fixture.CallAsync<ReadReceiptDto>(_http, _tokens, _participant.UserId, HttpMethod.Post,
        new(_apis.Select(_index, _api), $"api/v1/chat/conversations/{_participant.ConversationId}/read"),
        new { conversationId = _participant.ConversationId, sequence = AppliedSequence }, ct);
      if (receipt.ConversationId != _participant.ConversationId || receipt.Sequence < AppliedSequence)
        throw new InvalidDataException("Read marker acknowledgement did not match authoritative applied history.");
      _lastRead = DateTimeOffset.UtcNow;
    }
  }

  public async Task FailoverAsync(Uri unavailable, CancellationToken ct)
  {
    if (_api != unavailable && Connected) return;
    await ReplaceAsync(ct);
  }

  private async Task ReplaceAsync(CancellationToken ct)
  {
    await _hubGate.WaitAsync(ct);
    HubConnection? replacement = null;
    try
    {
      var api = _apis.Select(_index);
      Fixture.AccessToken(_tokens, _participant.UserId, fresh: true);
      replacement = CreateHub(api);
      await replacement.StartAsync(ct);
      var previous = _hub;
      _hub = replacement;
      replacement = null;
      _api = api;
      _online.Set(_index, true);
      if (previous is not null) await previous.DisposeAsync();
      Wake();
    }
    finally
    {
      if (replacement is not null) await replacement.DisposeAsync();
      _hubGate.Release();
    }
  }

  private async Task RotateAsync(CancellationToken ct)
  {
    try
    {
      var renewAt = DateTimeOffset.UtcNow.AddMinutes(20).AddSeconds(_index % 180);
      while (!ct.IsCancellationRequested)
      {
        await Task.Delay(TimeSpan.FromSeconds(5), ct);
        if (Connected && DateTimeOffset.UtcNow < renewAt) continue;
        try
        {
          await ReplaceAsync(ct);
          renewAt = DateTimeOffset.UtcNow.AddMinutes(20);
        }
        catch (Exception error) when (!ct.IsCancellationRequested && Program.IsConnectionFailure(error))
        {
          _ledger.Failure();
        }
      }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
  }

  public async ValueTask DisposeAsync()
  {
    await _lifetime.CancelAsync();
    if (_listen is not null) await _listen;
    if (_rotate is not null) await _rotate;
    if (_hub is not null) await _hub.DisposeAsync();
    _online.Set(_index, false);
    _lifetime.Dispose();
    _hubGate.Dispose();
  }
}
