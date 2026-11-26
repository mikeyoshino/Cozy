namespace Cozy.Api.UnitTests.Features.Promotions;

using Cozy.Domain.Features.Promotions;
using Xunit;

public sealed class OfferPricingTests
{
  [Theory]
  [InlineData(100, "Amount", 120, 0)]
  [InlineData(199.99, "Percent", 15, 169.99)]
  [InlineData(100, "Benefit", 0, 100)]
  public void Server_calculates_nonnegative_price_per_unit(decimal price, string kind, decimal value, decimal expected)
    => Assert.Equal(expected, OfferPricing.UnitPrice(price, kind, value));
}
