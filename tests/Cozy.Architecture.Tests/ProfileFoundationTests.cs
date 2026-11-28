namespace Cozy.Architecture.Tests;

using Cozy.Domain.Features.Genres;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Media;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed class ProfileFoundationTests
{
  [Fact]
  public void Social_foundation_uses_principal_clr_key_types_real_foreign_keys_and_bounded_photo_positions()
  {
    using var db = new CozyDbContext(new DbContextOptionsBuilder<CozyDbContext>()
      .UseNpgsql("Host=127.0.0.1;Database=model_only;Username=model_only").Options);
    var profile = db.Model.GetEntityTypes().SingleOrDefault(x => x.ClrType.Name == "UserProfile");
    Assert.NotNull(profile);
    Assert.Equal("user_profiles", profile.GetTableName());
    Assert.Equal(typeof(UserId), profile.FindPrimaryKey()!.Properties.Single().ClrType);
    Assert.Equal("date", profile.FindProperty("BirthDate")!.GetColumnType());
    Assert.True(profile.FindProperty("Version")!.IsConcurrencyToken);
    Assert.Contains(profile.GetForeignKeys(), x => x.PrincipalEntityType.ClrType == typeof(User));

    foreach (var entityName in new[] { "UserGenre", "PublicProfilePhoto", "UserBlock" })
    {
      var entity = db.Model.GetEntityTypes().SingleOrDefault(x => x.ClrType.Name == entityName);
      Assert.NotNull(entity);
      Assert.Equal(2, entity.FindPrimaryKey()!.Properties.Count);
      foreach (var fk in entity.GetForeignKeys())
        Assert.Equal(fk.PrincipalKey.Properties.Select(x => x.ClrType), fk.Properties.Select(x => x.ClrType));
      if (entityName == "UserGenre")
      {
        Assert.Contains(entity.GetForeignKeys(), x => x.PrincipalEntityType.ClrType == typeof(Genre));
        Assert.Contains(entity.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual(["GenreId", "UserId"]));
      }
      if (entityName == "PublicProfilePhoto")
      {
        Assert.Contains(entity.GetForeignKeys(), x => x.PrincipalEntityType.ClrType == typeof(MediaAsset));
        Assert.Contains(entity.GetIndexes(), x => x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual(["UserId", "Position"]));
      }
      if (entityName == "UserBlock")
      {
        Assert.Equal(2, entity.GetForeignKeys().Count());
        Assert.Contains(entity.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual(["BlockedId", "BlockerId"]));
      }
    }
  }
}
