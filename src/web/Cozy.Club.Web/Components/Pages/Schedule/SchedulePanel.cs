namespace Cozy.Club.Web.Components.Pages.Schedule;

using System.Text.Json;
using Cozy.Contracts.Features.Gigs;
using Microsoft.AspNetCore.Components;

public abstract class SchedulePanel : ComponentBase
{
  [Inject] protected ClubApiClient Api { get; set; } = default!;
  [Parameter, EditorRequired] public StudioVenue Venue { get; set; } = default!;
  protected bool Busy { get; private set; }
  protected string? Error { get; private set; }
  protected string? Notice { get; private set; }
  private string? pendingRequest;
  private Guid pendingKey;

  protected void ClearFeedback()
  {
    Error = Notice = null;
  }

  protected async Task Run(Func<Task> work)
  {
    if (Busy)
    {
      return;
    }

    Busy = true;
    ClearFeedback();
    try { await work(); }
    catch (ClubApiException ex) { Error = ex.Message; }
    finally { Busy = false; }
  }

  protected Task Change(HttpMethod method, string path, object? body, string notice, Func<Task> refresh)
  {
    return Change(method, path, body, notice, refresh,
      key => Api.SendAsync<MutationResult>(method, Venue.Path(path), body, key.ToString()));
  }

  protected async Task Change(HttpMethod method, string path, object? body, string notice, Func<Task> refresh, Func<Guid, Task> send)
  {
    await Run(async () =>
    {
      var identity = $"{method} {path} {JsonSerializer.Serialize(body)}";
      if (identity != pendingRequest)
      {
        pendingKey = Guid.NewGuid();
        pendingRequest = identity;
      }
      await send(pendingKey);
      await refresh();
      pendingRequest = null;
      Notice = notice;
    });
  }

  protected static void Toggle(List<Guid> values, Guid id, bool isChecked)
  {
    if (isChecked && !values.Contains(id))
    {
      values.Add(id);
    }

    if (!isChecked)
    {
      values.Remove(id);
    }
  }
}
