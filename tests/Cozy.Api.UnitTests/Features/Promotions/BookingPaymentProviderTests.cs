namespace Cozy.Api.UnitTests.Features.Promotions;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cozy.Application.Features.Promotions;
using Cozy.Infrastructure.Features.Promotions;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class BookingPaymentProviderTests
{
  [Fact]
  public async Task Development_provider_authenticates_the_exact_payload()
  {
    const string secret = "test-callback-authentication-32-bytes";
    var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["BookingPayments:DevelopmentWebhookSecret"] = secret
    }).Build();
    var adapter = new DevelopmentBookingPaymentProvider(config);
    var notice = new VerifiedPayment("provider-event", "payment", Guid.NewGuid(), "merchant", 75m, "THB", true);
    var bytes = JsonSerializer.SerializeToUtf8Bytes(notice);
    var signed = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), bytes));
    var ct = TestContext.Current.CancellationToken;
    Assert.Equal(notice, await adapter.VerifyAsync(bytes, signed, ct));
    await Assert.ThrowsAsync<CommerceException>(() => adapter.VerifyAsync(bytes, null, ct));
    await Assert.ThrowsAsync<CommerceException>(() => adapter.VerifyAsync(bytes, "malformed", ct));
    await Assert.ThrowsAsync<CommerceException>(() => adapter.VerifyAsync(JsonSerializer.SerializeToUtf8Bytes(notice with { Amount = 1 }), signed, ct));
    await Assert.ThrowsAsync<CommerceException>(() => new UnconfiguredBookingPaymentProvider().VerifyAsync(bytes, signed, ct));
  }
}
