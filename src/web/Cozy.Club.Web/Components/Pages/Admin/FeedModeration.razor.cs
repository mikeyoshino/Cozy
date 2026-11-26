namespace Cozy.Club.Web.Components.Pages.Admin;
using System.Security.Claims;
using Cozy.Contracts.Features.Feed.V2;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Localization;

public partial class FeedModeration
{
  [Inject]
  public IStringLocalizer<AdminResource> L { get; set; } = default!;

  [Inject]
  public PlatformAdminClient Api { get; set; } = default!;

  [Inject]
  public AuthenticationStateProvider Authentication { get; set; } = default!;

  private string tab = "posts", status = "", query = "", reason = "", decision = "dismiss";
  private string? error, notice, cursor, nextCursor;
  private bool busy, hasMore;
  private int mediaPage = 1;
  private readonly Stack<string?> cursors = new();
  private IReadOnlyList<PostDetails> posts = [];
  private IReadOnlyList<ReportRow> reports = [];
  private IReadOnlyList<MediaRow> media = [];
  private IReadOnlyList<AuditRow> audit = [];
  private PostDetails? selectedPost;
  private ReportRow? selectedReport;
  private MediaRow? selectedMedia;
  private string[] Statuses => tab switch
  {
    "posts" => ["Published", "PendingMedia", "Failed", "Removed", "Deleted"],
    "reports" => ["Open", "Assigned", "Resolved"],
    _ => ["Pending", "Uploaded", "Processing", "Ready", "Failed", "Expired", "Deleted"]
  };

  protected override async Task OnInitializedAsync()
  {
    var user = (await Authentication.GetAuthenticationStateAsync()).User;
    if (user.IsInRole("Admin") && user.HasClaim(c => c.Type == PlatformAdminSessions.SessionClaim))
    {
      await LoadAsync();
    }
  }

  private async Task RunAsync(Func<Task> action)
  {
    if (busy)
    {
      return;
    }

    busy = true;
    error = null;
    notice = null;
    try
    {
      await action();
    }
    catch (Exception ex)when (ex is InvalidOperationException or HttpRequestException or System.Text.Json.JsonException or TaskCanceledException)
    {
      error = ex is InvalidOperationException ? ex.Message : L["Text060"];
    }
    finally
    {
      busy = false;
    }
  }

  private Task LoadAsync()
  {
    return RunAsync(LoadCoreAsync);
  }

  private async Task LoadCoreAsync()
  {
    var filters = $"status={Uri.EscapeDataString(status)}&q={Uri.EscapeDataString(query)}&limit=20&cursor={Uri.EscapeDataString(cursor ?? "")}";
    if (tab == "posts")
    {
      var page = await Api.SendAsync<CursorPage<PostDetails>>($"api/v1/moderation/posts?{filters}");
      posts = page.Items;
      nextCursor = page.NextCursor;
      hasMore = page.HasMore;
    }
    else if (tab == "reports")
    {
      var page = await Api.SendAsync<CursorPage<ReportRow>>($"api/v1/moderation/reports?{filters}");
      reports = page.Items;
      nextCursor = page.NextCursor;
      hasMore = page.HasMore;
    }
    else
    {
      var page = await Api.SendAsync<MediaPage>($"api/v1/moderation/media/jobs?status={Uri.EscapeDataString(status)}&page={mediaPage}&pageSize=20");
      media = page.Items;
      hasMore = page.Total > mediaPage * 20;
    }
  }

  private async Task SwitchAsync(string value)
  {
    if (busy)
    {
      return;
    }

    tab = value;
    status = "";
    query = "";
    Close();
    await RefreshAsync();
  }

  private Task RefreshAsync()
  {
    cursor = null;
    cursors.Clear();
    mediaPage = 1;
    return LoadAsync();
  }

  private Task NextAsync()
  {
    if (busy || !hasMore)
    {
      return Task.CompletedTask;
    }

    if (tab == "media")
    {
      mediaPage++;
    }
    else
    {
      cursors.Push(cursor);
      cursor = nextCursor;
    }

    return LoadAsync();
  }

  private Task PreviousAsync()
  {
    if (busy)
    {
      return Task.CompletedTask;
    }

    if (tab == "media")
    {
      mediaPage = Math.Max(1, mediaPage - 1);
    }
    else if (cursors.Count > 0)
    {
      cursor = cursors.Pop();
    }

    return LoadAsync();
  }

  private Task OpenPostAsync(Guid id)
  {
    return RunAsync(async () =>
    {
      Close();
      await LoadPostAsync(id);
    });
  }

  private async Task LoadPostAsync(Guid id)
  {
    selectedPost = await Api.SendAsync<PostDetails>($"api/v1/moderation/posts/{id}");
    audit = await Api.SendAsync<IReadOnlyList<AuditRow>>($"api/v1/moderation/posts/{id}/audit");
    if (selectedReport is { } report)
    {
      var reportAudit = await Api.SendAsync<IReadOnlyList<AuditRow>>($"api/v1/moderation/reports/{report.Id}/audit");
      audit = audit.Concat(reportAudit).OrderByDescending(entry => entry.Timestamp).ToArray();
    }
  }

  private Task OpenReportAsync(Guid id)
  {
    return RunAsync(async () =>
    {
      Close();
      selectedReport = await Api.SendAsync<ReportRow>($"api/v1/moderation/reports/{id}");
      await LoadPostAsync(selectedReport.PostId);
    });
  }

  private void SelectMedia(MediaRow job)
  {
    Close();
    selectedMedia = job;
  }

  private void Close()
  {
    selectedPost = null;
    selectedReport = null;
    selectedMedia = null;
    audit = [];
    reason = "";
  }

  private Task ModerateAsync()
  {
    return RunAsync(async () =>
    {
      if (selectedPost is not { } post || string.IsNullOrWhiteSpace(reason))
      {
        return;
      }

      await Api.SendAsync<PostState>($"api/v1/moderation/posts/{post.Id}/{(post.Status == "Removed" ? "restore" : "remove")}", new ModerationInput(reason, post.Version));
      await LoadPostAsync(post.Id);
      await LoadCoreAsync();
      reason = "";
      notice = L["Text061"];
    });
  }

  private Task AssignAsync()
  {
    return ReportActionAsync("assign");
  }

  private Task ResolveAsync()
  {
    return ReportActionAsync("resolve");
  }

  private Task ReportActionAsync(string action)
  {
    return RunAsync(async () =>
    {
      if (selectedReport is not { } report || string.IsNullOrWhiteSpace(reason))
      {
        return;
      }

      var actor = (await Authentication.GetAuthenticationStateAsync()).User.FindFirstValue(ClaimTypes.NameIdentifier);
      selectedReport = await Api.SendAsync<ReportRow>($"api/v1/moderation/reports/{report.Id}/{action}", new ModerationInput(reason, report.Version, action == "resolve" ? decision : null, action == "assign" ? Guid.Parse(actor!) : null));
      await LoadPostAsync(report.PostId);
      await LoadCoreAsync();
      reason = "";
      notice = L["Text061"];
    });
  }

  private Task RetryAsync()
  {
    return RunAsync(async () =>
    {
      if (selectedMedia is not { } job || string.IsNullOrWhiteSpace(reason))
      {
        return;
      }

      await Api.SendAsync<System.Text.Json.JsonElement>($"api/v1/moderation/media/{job.MediaId}/retry", new { reason, expectedVersion = job.Version });
      Close();
      await LoadCoreAsync();
      notice = L["Text062"];
    });
  }

  private static string Date(DateTimeOffset? value)
  {
    return value?.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm") ?? "—";
  }

  private string AuditState(string value)
  {
    if (!value.StartsWith('{'))
    {
      return Label(value);
    }

    try
    {
      using var document = System.Text.Json.JsonDocument.Parse(value);
      var root = document.RootElement;
      return root.TryGetProperty("Status", out var state) ? Label(state.GetString() ?? "") : L["Text063"];
    }
    catch (System.Text.Json.JsonException)
    {
      return L["Text063"];
    }
  }

  private string Label(string value)
  {
    return value.ToLowerInvariant() switch
    {
      "media_processing_unavailable" => L["Text064"],
      "media_invalid_image" => L["Text065"],
      "uploaded" => L["Text066"],
      "expired" => L["Text067"],
      "feedreportsmanage" => L["Text068"],
      "feedpostsmoderate" => L["Text069"],
      "dismiss" => L["Text070"],
      "remove" => L["Text026"],
      "published" => L["Text071"],
      "pendingmedia" => L["Text072"],
      "failed" => L["Text073"],
      "removed" => L["Text074"],
      "deleted" => L["Text075"],
      "open" => L["Text076"],
      "assigned" => L["Text077"],
      "resolved" => L["Text078"],
      "pending" => L["Text079"],
      "processing" => L["Text080"],
      "ready" => L["Text081"],
      "harassment" => L["Text082"],
      "hate" => L["Text083"],
      "spam" => L["Text084"],
      "privacy" => L["Text085"],
      "other" => L["Text086"],
      _ => value
    };
  }

  public sealed record ReportRow(Guid Id, Guid ReporterId, Guid PostId, string Reason, string Status, Guid? ReviewerId, string? Resolution, long Version, DateTimeOffset CreatedAt);
  public sealed record AuditRow(Guid Id, Guid ActorId, Guid TargetId, string Permission, string Before, string After, string Reason, DateTimeOffset Timestamp);
  public sealed record MediaRow(Guid MediaId, Guid OwnerId, string Status, int Attempts, string? ErrorCode, DateTimeOffset CreatedAt, long Version);
  public sealed record MediaPage(IReadOnlyList<MediaRow> Items, int Total, int Page, int PageSize);
}
