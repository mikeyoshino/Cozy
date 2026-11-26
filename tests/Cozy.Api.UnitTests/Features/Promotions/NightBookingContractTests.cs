namespace Cozy.Api.UnitTests.Features.Promotions;

using System.Text.Json;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Xunit;

public sealed class NightBookingContractTests
{
  [Fact]
  public void Table_selection_accepts_the_public_product_name_and_rejects_client_totals()
  {
    var payload = """{"venueId":"00000000-0000-0000-0000-000000000001","productKind":"Table","serviceDate":"2026-11-27"}""";
    var hold = JsonSerializer.Deserialize<HoldInput>(payload, JsonSerializerOptions.Web);
    Assert.Equal(BookingProductKind.Table, hold!.ProductKind);
    Assert.Equal(new DateOnly(2026, 11, 27), hold.ServiceDate);
    Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<HoldInput>(
      payload.Replace("}", ""","payNow":1}"""), JsonSerializerOptions.Web));
  }
}
