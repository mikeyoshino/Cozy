namespace Cozy.Server.UnitTests.Features.Gigs;

using Cozy.Domain.Features.Gigs;
using Xunit;

public sealed class PerformanceTests
{
  [Fact]
  public void Bangkok_service_night_has_real_instants_across_midnight()
  {
    var venueId = Guid.NewGuid();
    var gig = Gig.Schedule(venueId, new DateOnly(2026, 11, 23), new TimeOnly(23, 30), new TimeOnly(1, 0),
      [Guid.NewGuid()], "Asia/Bangkok");
    Assert.Equal(GigStatus.Published, gig.Status);
    Assert.Equal(1, gig.Version);
    Assert.Equal(venueId, gig.StageId);
    Assert.Equal(new DateTimeOffset(2026, 11, 23, 16, 30, 0, TimeSpan.Zero), gig.StartsAtUtc);
    Assert.Equal(new DateTimeOffset(2026, 11, 23, 18, 0, 0, TimeSpan.Zero), gig.EndsAtUtc);
    Assert.True(gig.EndsNextDay);
    gig.Cancel();
    Assert.Equal(GigStatus.Cancelled, gig.Status);
    Assert.Equal(2, gig.Version);
  }

  [Fact]
  public void Before_four_am_uses_the_previous_service_night()
  {
    var now = new DateTimeOffset(2026, 11, 23, 18, 10, 0, TimeSpan.Zero);
    Assert.Equal(new DateOnly(2026, 11, 23), PerformanceTime.ServiceDate(now, "Asia/Bangkok"));
  }
}
