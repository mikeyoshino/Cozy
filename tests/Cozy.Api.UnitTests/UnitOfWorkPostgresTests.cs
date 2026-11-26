namespace Cozy.Api.UnitTests;

using Cozy.Application.Abstractions;
using Cozy.Domain.Features.Artists;
using Cozy.Domain.Features.Genres;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

public sealed class UnitOfWorkPostgresTests
{
  [Fact]
  public async Task Repositories_share_tracking_and_only_committed_work_reaches_other_connections()
  {
    var connection = Environment.GetEnvironmentVariable("COZY_TEST_POSTGRES");
    Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set COZY_TEST_POSTGRES to exercise transaction boundaries.");
    var database = new NpgsqlConnectionStringBuilder(connection) { Database = $"cozy_uow_test_{Guid.NewGuid():N}" };
    var options = new DbContextOptionsBuilder<CozyDbContext>().UseNpgsql(database.ConnectionString, pg => pg.EnableRetryOnFailure()).Options;
    var ct = TestContext.Current.CancellationToken;
    await using var db = new CozyDbContext(options);
    await using var observer = new CozyDbContext(options);
    try
    {
      await db.Database.MigrateAsync(ct);
      IUnitOfWork unitOfWork = db;
      var genres = unitOfWork.Repository<Genre>();
      var artists = unitOfWork.Repository<Artist>();
      async Task<bool> SavePair()
      {
        var genre = Genre.Create("night", "Night", 1);
        genres.Add(genre);
        artists.Add(Artist.Create("Night Quartet", true, [genre.Id.Value]));
        Assert.Same(genre, await genres.FindByKeyAsync([genre.Id], ct));
        await unitOfWork.SaveChangesAsync(ct);
        Assert.False(await observer.Genres.AnyAsync(ct));
        Assert.False(await observer.Artists.AnyAsync(ct));
        return true;
      }

      await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteInTransactionAsync<bool>(async () =>
      {
        await SavePair();
        throw new InvalidOperationException("Abort after flushing both repositories.");
      }, ct));
      Assert.False(await observer.Genres.AnyAsync(ct));
      Assert.False(await observer.Artists.AnyAsync(ct));

      await unitOfWork.ExecuteInTransactionAsync(SavePair, ct, shouldCommit: _ => false);
      Assert.False(await observer.Genres.AnyAsync(ct));
      Assert.False(await observer.Artists.AnyAsync(ct));

      await unitOfWork.ExecuteInTransactionAsync(SavePair, ct);
      Assert.Equal(1, await observer.Genres.CountAsync(ct));
      Assert.Equal(1, await observer.Artists.CountAsync(ct));

      genres.Add(Genre.Create("day", "Day", 2));
      await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteInTransactionAsync(() => Task.FromResult(true), ct));
      await unitOfWork.SaveChangesAsync(ct);
      Assert.Equal(2, await observer.Genres.CountAsync(ct));
    }
    finally
    {
      await db.Database.EnsureDeletedAsync(CancellationToken.None);
    }
  }
}
