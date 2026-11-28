namespace Cozy.Social.Capacity;

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cozy.Api.Identity;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.CreateParty;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Profiles;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

public sealed record Participant(Guid UserId, Guid ConversationId, long Baseline, Guid? PartyId = null);
public sealed record PartySeed(Guid HostId, Guid[] Users, Guid? PartyId = null, Guid? RoomId = null);
public sealed record CapacityFixture(string Scenario, Participant[] Participants, PartySeed[]? Parties = null);

public static class Fixture
{
  public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
  {
    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    WriteIndented = true
  };
  private static IReadOnlyDictionary<Guid, User> _identities = new Dictionary<Guid, User>();
  private static readonly ConcurrentDictionary<Guid, CachedToken> AccessTokens = new();

  public static TokenService Tokens() => new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
  {
    ["Jwt:Key"] = Required("COZY_SOCIAL_CAPACITY_JWT_KEY"),
    ["Jwt:Issuer"] = Required("COZY_SOCIAL_CAPACITY_JWT_ISSUER"),
    ["Jwt:Audience"] = Required("COZY_SOCIAL_CAPACITY_JWT_AUDIENCE")
  }).Build());

  public static User Identity(Guid id) => _identities.TryGetValue(id, out var user) ? user :
    throw new InvalidOperationException("Token issuance requires a persisted owned capacity identity.");

  public static string AccessToken(TokenService tokens, Guid user, bool fresh = false)
  {
    var now = DateTimeOffset.UtcNow;
    if (!fresh && AccessTokens.TryGetValue(user, out var cached) && cached.RenewAt > now) return cached.Value;
    var next = new CachedToken(tokens.CreateAccessToken(Identity(user)),
      now.AddMinutes(20).AddSeconds((uint)user.GetHashCode() % 180));
    AccessTokens[user] = next;
    return next.Value;
  }

  public static string Required(string name) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value :
    throw new InvalidOperationException($"Required isolated capacity configuration: {name}");

  public static string OwnedDatabase()
  {
    return ValidateDatabase(Required("COZY_SOCIAL_CAPACITY_DATABASE"));
  }

  public static string ValidateDatabase(string value)
  {
    var connection = new NpgsqlConnectionStringBuilder(value);
    if (connection.Database?.StartsWith("cozy_social_capacity_", StringComparison.Ordinal) != true ||
        connection.Database.Length <= "cozy_social_capacity_".Length || connection.Port == 5432)
      throw new InvalidOperationException("Capacity only accepts owned cozy_social_capacity_* databases.");
    return connection.ConnectionString;
  }

  public static CozyDbContext Database() => new(new DbContextOptionsBuilder<CozyDbContext>()
    .UseNpgsql(OwnedDatabase()).Options);

  public static async Task<CapacityFixture> SeedAsync(CapacityOptions options, CancellationToken ct)
  {
    if ((options.Scenario is "distributed" or "media") && options.Connections % 2 != 0)
      throw new ArgumentException("Accepted direct-room seeding requires an even participant count.");
    await using var db = Database();
    await db.Database.MigrateAsync(ct);
    if (await db.Users.AnyAsync(ct))
      throw new InvalidOperationException("Capacity seed requires an empty owned database.");
    var users = Enumerable.Range(0, options.Connections)
      .Select(index => User.Register($"+669{index:00000000}", $"Capacity {index}")).ToArray();
    db.Users.AddRange(users);
    foreach (var user in users)
    {
      user.Verify();
      var profile = UserProfile.Create(user.Id);
      profile.Update("", new DateOnly(1998, 1, 1), 0, DateOnly.FromDateTime(DateTime.UtcNow));
      db.UserProfiles.Add(profile);
    }
    await db.SaveChangesAsync(ct);
    var participants = new List<Participant>(users.Length);
    var parties = new List<PartySeed>();
    var directCount = options.Scenario == "hot-party" ? 0 :
      options.Scenario == "media" || users.Length < 20 ? users.Length : users.Length - users.Length / 50 * 10;
    for (var index = 0; index < directCount; index += 2)
    {
      var a = users[index];
      var b = users[index + 1];
      var room = Conversation.Direct(a.Id, b.Id);
      db.Conversations.Add(room);
      db.ConversationMembers.AddRange(ConversationMember.Join(room.Id, a.Id, 0), ConversationMember.Join(room.Id, b.Id, 0));
      room.ApplyDirectSend(a.Id, false);
      var intro = ChatMessage.Saved(room.Id, a.Id, Guid.NewGuid(), room.AllocateSequence(),
        DateTimeOffset.UtcNow, "Capacity introduction", null, PayloadDigest.Hash("Capacity introduction", null));
      room.ApplyDirectSend(b.Id, false);
      var reply = ChatMessage.Saved(room.Id, b.Id, Guid.NewGuid(), room.AllocateSequence(),
        DateTimeOffset.UtcNow, "Capacity reply", null, PayloadDigest.Hash("Capacity reply", null));
      db.ChatMessages.AddRange(intro, reply);
      participants.Add(new(a.Id.Value, room.Id, 2));
      participants.Add(new(b.Id.Value, room.Id, 2));
    }
    await db.SaveChangesAsync(ct);
    var partySize = options.Scenario == "hot-party" ? users.Length : 10;
    foreach (var group in users.Skip(directCount).Chunk(partySize))
    {
      var ids = group.Select(user => user.Id.Value).ToArray();
      parties.Add(new(ids[0], ids));
      participants.AddRange(ids.Select(user => new Participant(user, Guid.Empty, 0)));
    }
    var fixture = new CapacityFixture(options.Scenario, participants.ToArray(), parties.ToArray());
    Directory.CreateDirectory(options.OutputDirectory);
    await SaveAsync(Path.Combine(options.OutputDirectory, "fixture.json"), fixture, ct);
    return fixture;
  }

  public static async Task<CapacityFixture> LoadAsync(CapacityOptions options, TokenService tokens, HttpClient http, CancellationToken ct)
  {
    var path = CapacityOptions.OwnedPath(Required("COZY_SOCIAL_CAPACITY_FIXTURE"));
    var fixture = JsonSerializer.Deserialize<CapacityFixture>(await File.ReadAllTextAsync(path, ct), Json)
      ?? throw new InvalidDataException("Owned capacity fixture is empty.");
    if (fixture.Scenario != options.Scenario || fixture.Participants.Length != options.Connections ||
        fixture.Participants.Any(p => p.UserId == Guid.Empty) ||
        fixture.Participants.Select(p => p.UserId).Distinct().Count() != options.Connections)
      throw new InvalidDataException("Fixture must have the exact distinct persisted workload participants.");
    await using (var db = Database())
    {
      var users = await db.Users.AsNoTracking().ToArrayAsync(ct);
      _identities = users.ToDictionary(user => user.Id.Value);
      AccessTokens.Clear();
    }
    if (fixture.Participants.Any(p => !_identities.ContainsKey(p.UserId)))
      throw new InvalidDataException("Capacity fixture contains an identity absent from its owned database.");
    var parties = fixture.Parties ?? [];
    var preparationRetries = new ConcurrentDictionary<int, int>();
    for (var index = 0; index < parties.Length; index++)
    {
      var seed = parties[index];
      PartyDto party;
      if (seed.PartyId is null)
      {
        var start = DateTime.UtcNow.AddDays(1);
        party = await CallAsync<PartyDto>(http, tokens, seed.HostId, HttpMethod.Post,
          new(options.Apis[0], "api/v1/parties"),
          new CreatePartyCommand("Owned capacity party", null, "Isolated test venue",
            DateOnly.FromDateTime(start), TimeOnly.FromDateTime(start), DateOnly.FromDateTime(start.AddDays(2)),
            TimeOnly.FromDateTime(start), seed.Users.Length, 20, null, "Etc/UTC"), ct);
        parties[index] = seed = seed with { PartyId = party.Id, RoomId = party.ConversationId };
        fixture = fixture with { Parties = parties };
        await SaveAsync(path, fixture, ct);
      }
      var approved = new HashSet<Guid>();
      string? cursor = null;
      do
      {
        var page = await CallAsync<PartyMemberPage>(http, tokens, seed.HostId, HttpMethod.Get,
          new(options.Apis[0], $"api/v1/parties/{seed.PartyId}/members?limit=100" +
            (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor))), null, ct);
        foreach (var member in page.Items) if (member.State is "approved" or "Approved") approved.Add(member.UserId);
        cursor = page.NextCursor;
      } while (cursor is not null);
      using var gate = new SemaphoreSlim(16);
      try
      {
        await Parallel.ForEachAsync(seed.Users.Where(user => user != seed.HostId && !approved.Contains(user)),
          new ParallelOptions { MaxDegreeOfParallelism = 16, CancellationToken = ct }, async (user, cancellation) =>
          {
            await PrepareMembershipAsync(user,
              new(options.Apis[0], $"api/v1/parties/{seed.PartyId}/requests"), cancellation);
            await PrepareMembershipAsync(seed.HostId,
              new(options.Apis[0], $"api/v1/parties/{seed.PartyId}/requests/{user}/approve"), cancellation);
          });
      }
      finally { await SavePreparationAsync(false); }
      var ids = seed.Users.ToHashSet();
      fixture = fixture with
      {
        Participants = fixture.Participants.Select(p => ids.Contains(p.UserId)
          ? p with { ConversationId = seed.RoomId!.Value, PartyId = seed.PartyId } : p).ToArray()
      };
      await SaveAsync(path, fixture, ct);
    }
    if (!await VerifyMembershipAsync(fixture, options, ct))
      throw new InvalidDataException("Fixture is not the exact authoritative approved/accepted membership graph.");
    await SavePreparationAsync(true);
    return fixture;

    async Task PrepareMembershipAsync(Guid user, Uri endpoint, CancellationToken cancellation)
    {
      // These two membership operations are idempotent; measured sends never use this setup retry policy.
      for (var attempt = 0; ; attempt++)
      {
        try
        {
          await CallAsync<PartyDto>(http, tokens, user, HttpMethod.Post, endpoint, null, cancellation);
          return;
        }
        catch (HttpRequestException error) when (attempt < 2 && IsMembershipPreparationRetryable(error))
        {
          preparationRetries.AddOrUpdate((int)error.StatusCode!.Value, 1, (_, count) => count + 1);
          await Task.Delay(TimeSpan.FromSeconds(1), cancellation);
        }
      }
    }

    Task SavePreparationAsync(bool membershipVerified) => Program.SaveAsync(options, "membership-preparation.json", new
    {
      maximumAttemptsPerIdempotentMembershipOperation = 3,
      transientGatewayRetries = preparationRetries.ToDictionary(),
      retriesAppliedToHealthyWorkload = false,
      authoritativeMembershipVerified = membershipVerified,
      recordedAt = DateTimeOffset.UtcNow
    }, CancellationToken.None);
  }

  public static bool IsMembershipPreparationRetryable(HttpRequestException error) =>
    error.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable;

  public static async Task<bool> VerifyMembershipAsync(CapacityFixture fixture, CapacityOptions options, CancellationToken ct)
  {
    await using var db = Database();
    var roomIds = fixture.Participants.Select(p => p.ConversationId).Distinct().ToArray();
    if (roomIds.Any(room => room == Guid.Empty)) return false;
    var members = await db.ConversationMembers.AsNoTracking()
      .Where(member => roomIds.Contains(member.ConversationId) && member.Active).ToArrayAsync(ct);
    var actual = members.Select(member => (member.ConversationId, member.UserId.Value)).ToHashSet();
    var expected = fixture.Participants.Select(p => (p.ConversationId, p.UserId)).ToHashSet();
    if (!actual.SetEquals(expected)) return false;
    if (options.Scenario == "hot-party")
    {
      if (roomIds.Length != 1 || fixture.Parties is not { Length: 1 }) return false;
      var partyId = fixture.Parties[0].PartyId;
      var party = await db.Parties.AsNoTracking().SingleAsync(p => p.Id == partyId, ct);
      if (party.ApprovedCount != options.Connections || party.Capacity != options.Connections ||
          !expected.Contains((roomIds[0], party.HostId.Value))) return false;
    }
    return true;
  }

  public static async Task<T> CallAsync<T>(HttpClient http, TokenService tokens, Guid user, HttpMethod method,
    Uri uri, object? body, CancellationToken ct, string? idempotencyKey = null)
  {
    using var request = Request(tokens, user, method, uri);
    if (body is not null) request.Content = JsonContent.Create(body, options: Json);
    if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
    using var response = await http.SendAsync(request, ct);
    if (!response.IsSuccessStatusCode)
    {
      int? code = null;
      try { code = (await response.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(Json, ct))?.Code; }
      catch (JsonException) { }
      var operation = string.Join('/', uri.AbsolutePath.Split('/').Select(part =>
        Guid.TryParse(part, out _) ? "{id}" : part));
      throw new CapacityHttpException(response.StatusCode, code, method.Method + " " + operation);
    }
    var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<T>>(Json, ct);
    if (envelope is not { Success: true } || envelope.Data is null)
      throw new InvalidDataException("Capacity response did not contain a successful saved result.");
    return envelope.Data;
  }

  public static HttpRequestMessage Request(TokenService tokens, Guid user, HttpMethod method, Uri uri)
  {
    var request = new HttpRequestMessage(method, uri);
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken(tokens, user));
    return request;
  }

  private static Task SaveAsync(string path, CapacityFixture fixture, CancellationToken ct) =>
    File.WriteAllTextAsync(path, JsonSerializer.Serialize(fixture, Json), ct);
  private sealed record CachedToken(string Value, DateTimeOffset RenewAt);
}

public sealed class CapacityHttpException(System.Net.HttpStatusCode status, int? code, string operation)
  : HttpRequestException("An isolated capacity operation was rejected.", null, status)
{
  public int? Code { get; } = code;
  public string Operation { get; } = operation;
}
