namespace Cozy.Server.UnitTests.Features.Genres;

using Cozy.Domain.Common;
using Cozy.Domain.Features.Genres;
using Xunit;

public sealed class GenreTests
{
  [Fact]
  public void Slug_is_required_and_normalised_to_lowercase()
  {
    var genre = Genre.Create("Indie", "Indie", 1);
    Assert.Equal("indie", genre.Slug);
  }

  [Theory]
  [InlineData("")]
  [InlineData("has space")]
  [InlineData("UPPER!")]
  public void Invalid_slug_is_rejected(string slug) =>
    Assert.Throws<DomainException>(() => Genre.Create(slug, "Indie", 1));

  [Fact]
  public void Sort_order_cannot_be_negative() =>
    Assert.Throws<DomainException>(() => Genre.Create("indie", "Indie", -1));
}
