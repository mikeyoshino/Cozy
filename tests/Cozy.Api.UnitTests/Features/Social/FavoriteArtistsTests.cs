namespace Cozy.Api.UnitTests.Features.Social;

using Cozy.Domain.Features.Profiles;
using Xunit;

public sealed class FavoriteArtistsTests
{
  [Fact]
  public void Public_music_preferences_store_real_bounded_artist_names()
  {
    var profile = UserProfile.Create(new Cozy.Domain.Features.Identity.UserId(Guid.NewGuid()));
    var method = typeof(UserProfile).GetMethod("SetFavoriteArtists");
    Assert.NotNull(method);
    method.Invoke(profile, [new[] { " Dept ", "Yew", "dept" }]);
    Assert.Equal(new[] { "Dept", "Yew" }, Assert.IsType<string[]>(typeof(UserProfile).GetProperty("FavoriteArtists")!.GetValue(profile)));
    Assert.Throws<System.Reflection.TargetInvocationException>(() => method.Invoke(profile, [Enumerable.Range(0, 13).Select(x => $"Artist {x}").ToArray()]));
  }
}
