namespace Cozy.Api.UnitTests.Features.Social;

using Cozy.Api.UnitTests.Features.Identity;
using Cozy.Application;
using Cozy.Application.Abstractions;
using Cozy.Application.Features.Chat;
using Cozy.Api.Features.Chat;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Identity;
using Cozy.Infrastructure;
using Cozy.Infrastructure.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

internal sealed class ChatTestFixture(AuthTestDatabase database, User a, User b, User stranger) : IAsyncDisposable
{
  public AuthTestDatabase Database { get; } = database;
  public User A { get; } = a;
  public User B { get; } = b;
  public User Stranger { get; } = stranger;
  private readonly IDataProtectionProvider _protection = new EphemeralDataProtectionProvider();
  public static CancellationToken Ct => TestContext.Current.CancellationToken;

  public static async Task<ChatTestFixture> CreateAsync(params IInterceptor[] interceptors)
  {
    var database = await AuthTestDatabase.CreateAsync(interceptors);
    await using var db = database.Open();
    var a = User.RegisterEmail("chat-a@example.com", database.Hasher.Hash("long password"), "Alice");
    var b = User.RegisterEmail("chat-b@example.com", database.Hasher.Hash("long password"), "Bob");
    var stranger = User.RegisterEmail("chat-stranger@example.com", database.Hasher.Hash("long password"), "Stranger");
    db.AddRange(a, b, stranger);
    await db.SaveChangesAsync(Ct);
    return new(database, a, b, stranger);
  }

  public ServiceProvider Provider(User actor, Action<IServiceCollection>? configure = null)
  {
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddApplication(type => type.Namespace?.StartsWith("Cozy.Application.Features.Chat.", StringComparison.Ordinal) == true ||
      type.Namespace?.StartsWith("Cozy.Application.Features.Parties", StringComparison.Ordinal) == true);
    services.AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["ConnectionStrings:Cozy"] = Database.ConnectionString
    }).Build());
    services.AddScoped<ICurrentUser>(_ => new Caller(actor.Id.Value));
    services.AddScoped<CozyDbContext>(_ => Database.Open());
    services.AddSingleton<TimeProvider>(Database.Clock);
    services.AddSingleton(_protection);
    services.AddScoped<IChatCursor, ChatCursor>();
    services.AddScoped<Cozy.Application.Features.Parties.IPartyCursor, Cozy.Api.Features.Parties.PartyCursor>();
    configure?.Invoke(services);
    return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
  }

  public async Task<Result<ConversationDto>> Start(User actor, User recipient)
  {
    using var provider = Provider(actor);
    using var scope = provider.CreateScope();
    return await Dispatch<ConversationDto>(scope.ServiceProvider, Contract("StartDirect.StartDirectCommand", recipient.Id.Value));
  }

  public async Task<Result<MessageDto>> Send(User actor, Guid room, Guid nonce, string? text = "hello", Guid? attachment = null)
  {
    using var provider = Provider(actor);
    using var scope = provider.CreateScope();
    return await Dispatch<MessageDto>(scope.ServiceProvider, Message(room, nonce, text, attachment));
  }

  public static object Message(Guid room, Guid nonce, string? text = "hello", Guid? attachment = null) =>
    Contract("SendMessage.SendMessageCommand", room, nonce, text, attachment);
  public static async Task<Result<T>> Dispatch<T>(IServiceProvider provider, object command) =>
    Assert.IsType<Result<T>>(await provider.GetRequiredService<ISender>().Send(command, Ct));
  private static object Contract(string name, params object?[] arguments)
  {
    var type = typeof(ConversationDto).Assembly.GetType($"Cozy.Contracts.Features.Chat.{name}");
    Assert.NotNull(type);
    return Activator.CreateInstance(type, arguments)!;
  }
  public static T Success<T>(Result<T> result)
  {
    Assert.True(result.IsSuccess, result.Error?.Message);
    return result.Value!;
  }
  public ValueTask DisposeAsync() => Database.DisposeAsync();
  private sealed record Caller(Guid UserId) : ICurrentUser
  {
    public bool IsAuthenticated => true;
    public string Role => "User";
  }
}
