namespace Cozy.Club.Web.Components.Studio;

using Microsoft.AspNetCore.Components;

public abstract class StudioPanel : ComponentBase
{
  [Inject] protected ClubApiClient Api { get; set; } = default!;
  [Parameter, EditorRequired] public StudioVenue Venue { get; set; } = default!;
  protected bool Busy { get; private set; }
  protected bool Loaded { get; private set; }
  protected string? Error { get; private set; }
  protected string? Notice { get; private set; }

  protected static string ServiceDateKey(DateOnly date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

  protected static Guid? ParseGig(string? value)
  {
    if (string.IsNullOrWhiteSpace(value))
    {
      return null;
    }

    if (Guid.TryParse(value, out var gig) && gig != Guid.Empty)
    {
      return gig;
    }

    throw new ArgumentException("เลือกรหัสงานจากรายการ หรือกรอกรหัส UUID ของงาน");
  }

  protected abstract Task LoadAsync();
  protected override Task OnInitializedAsync() => ReloadAsync();
  protected Task ReloadAsync() => RunAsync(LoadAsync);

  protected async Task RunAsync(Func<Task> action, string? success = null)
  {
    if (Busy)
    {
      return;
    }

    Busy = true;
    Error = Notice = null;
    try
    {
      await action();
      Loaded = true;
      Notice = success;
    }
    catch (ClubApiException ex)
    {
      Error = ex.StatusCode == System.Net.HttpStatusCode.Conflict
        ? $"{ex.Message} · โหลดข้อมูลล่าสุดเพื่อตรวจสอบรายการก่อนลองอีกครั้ง" : ex.Message;
    }
    catch (ArgumentException ex)
    {
      Error = ex.Message;
    }
    finally
    {
      Busy = false;
    }
  }
}
