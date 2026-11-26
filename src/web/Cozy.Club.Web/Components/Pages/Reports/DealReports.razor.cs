namespace Cozy.Club.Web.Components.Pages.Reports;

using Cozy.Contracts.Features.Promotions;
using Microsoft.AspNetCore.WebUtilities;

public partial class DealReports
{
  private DateOnly From, Until, DisplayedFrom, DisplayedUntil;
  private DealReport[] Rows = [];

  protected override Task OnInitializedAsync()
  {
    Until = DateOnly.FromDateTime(Venue.Local(DateTimeOffset.UtcNow));
    From = Until.AddDays(-6);
    return base.OnInitializedAsync();
  }

  protected override async Task LoadAsync()
  {
    var from = From;
    var until = Until;

    if (until < from || until == DateOnly.MaxValue)
    {
      throw new ArgumentException("วันที่สิ้นสุดต้องไม่อยู่ก่อนวันเริ่ม");
    }

    var path = QueryHelpers.AddQueryString(Venue.Path("reports"), new Dictionary<string, string?>
    {
      ["from"] = Venue.Instant(from.ToDateTime(TimeOnly.MinValue)).ToString("O"),
      ["until"] = Venue.Instant(until.AddDays(1).ToDateTime(TimeOnly.MinValue)).ToString("O")
    });
    Rows = await Api.GetAsync<DealReport[]>(path);
    DisplayedFrom = from;
    DisplayedUntil = until;
  }
}
