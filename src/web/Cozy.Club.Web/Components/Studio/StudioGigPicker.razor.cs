namespace Cozy.Club.Web.Components.Studio;

using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Gigs;
using Microsoft.AspNetCore.Components;

public partial class StudioGigPicker
{
  [Inject] private ClubApiClient Api { get; set; } = default!;
  [Parameter, EditorRequired] public StudioVenue Venue { get; set; } = default!;
  [Parameter] public string? Value { get; set; }
  [Parameter] public EventCallback<string?> ValueChanged { get; set; }
  private IReadOnlyList<CalendarPerformance> Shows = [];
  private string? LookupError;

  protected override async Task OnInitializedAsync()
  {
    if (!Venue.Has(ClubPermission.ScheduleView))
    {
      return;
    }

    try
    {
      var calendar = await Api.GetAsync<CalendarView>(Venue.Path("performances"));
      Shows = calendar.Performances.Where(p => p.Status == "Published").ToArray();
    }
    catch (ClubApiException ex)
    {
      LookupError = $"โหลดรายชื่องานไม่สำเร็จ · {ex.Message} · กรอกรหัสงานได้โดยตรง";
    }
  }

  private Task ChangeAsync(ChangeEventArgs change) => ValueChanged.InvokeAsync(change.Value?.ToString());
}
