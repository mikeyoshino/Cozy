namespace Cozy.Architecture.Tests;

using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>
/// Builds the EF model without a database connection. Catches mapping regressions (typed-id
/// converters, uuid[] columns, snake_case names) before anyone starts Postgres.
/// </summary>
public sealed class PersistenceModelTests : IDisposable
{
  private readonly CozyDbContext dbContext = new(
    new DbContextOptionsBuilder<CozyDbContext>()
      .UseNpgsql("Host=localhost;Port=5432;Database=cozy;Username=cozy;Password=cozy")
      .Options);

  [Fact]
  public void Model_builds_and_uses_snake_case_names()
  {
    var entityTypes = dbContext.Model.GetEntityTypes().ToList();
    Assert.NotEmpty(entityTypes);

    var venue = entityTypes.Single(entity => entity.ClrType.Name == "Venue");
    Assert.Equal("venues", venue.GetTableName());

    var genreIds = venue.FindProperty("GenreIds");
    Assert.NotNull(genreIds);
    Assert.Equal("genre_ids", genreIds!.GetColumnName());
  }

  [Fact]
  public void Genres_table_uses_snake_case()
  {
    var genre = dbContext.Model.GetEntityTypes().Single(e => e.ClrType.Name == "Genre");
    Assert.Equal("genres", genre.GetTableName());
  }

  public void Dispose() => dbContext.Dispose();
}
