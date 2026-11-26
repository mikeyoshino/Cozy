namespace Cozy.Api.UnitTests.Features.Radar;

using Cozy.Infrastructure;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

public sealed class DevelopmentArtistPhotosTests
{
  [Fact]
  public async Task Reopening_the_demo_replaces_only_an_unedited_placeholder_once()
  {
    var connection = Environment.GetEnvironmentVariable("COZY_TEST_POSTGRES");
    Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set COZY_TEST_POSTGRES to exercise development seed upgrades.");
    var database = new NpgsqlConnectionStringBuilder(connection) { Database = $"cozy_demo_photo_{Guid.NewGuid():N}" };
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["ConnectionStrings:Cozy"] = database.ConnectionString
    }).Build();
    await using var services = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
    await using var scope = services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<CozyDbContext>();
    var ct = TestContext.Current.CancellationToken;
    try
    {
      await services.EnsureDatabaseAndSeedAsync();
      var artists = db.Artists.AsNoTracking();
      var seeded = await artists.SingleAsync(a => a.Name == "The Midnight Owls", ct);
      await artists.Where(a => a.Id == seeded.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.ImageUrl,
        "https://picsum.photos/seed/midnight-owls/200"), ct);
      const string custom = "https://example.test/venue/portrait.jpg";
      await artists.Where(a => a.Name == "YEW").ExecuteUpdateAsync(s => s.SetProperty(a => a.ImageUrl, custom), ct);

      await services.EnsureDatabaseAndSeedAsync();
      await services.EnsureDatabaseAndSeedAsync();

      var updated = await artists.SingleAsync(a => a.Id == seeded.Id, ct);
      Assert.Equal(seeded.ImageUrl, updated.ImageUrl);
      Assert.Equal(seeded.Version + 1, updated.Version);
      Assert.Equal(custom, (await artists.SingleAsync(a => a.Name == "YEW", ct)).ImageUrl);
    }
    finally
    {
      await db.Database.EnsureDeletedAsync(CancellationToken.None);
    }
  }
}
