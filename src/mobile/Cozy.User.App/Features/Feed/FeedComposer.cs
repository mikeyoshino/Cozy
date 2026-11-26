namespace Cozy.User.App.Features.Feed;

using System.Net.Http.Headers;
using Cozy.Contracts.Features.Feed.V2;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Feed;
using Cozy.Mobile.Shared.Media;
using static FeedCard;
using static FeedViewModel;

public partial class FeedPage
{
  private readonly SemaphoreSlim composerGate = new(1);
  private Button ComposerCommand(string key, Func<Task> action)
  {
    var ct = Ct;
    return Command(key, async () =>
    {
      if (!await composerGate.WaitAsync(0, ct))
      {
        return;
      }

      var panel = overlay;
      try
      {
        if (panel is not null)
        {
          panel.IsEnabled = false;
        }

        ct.ThrowIfCancellationRequested();
        await action();
      }
      finally
      {
        if (panel is not null)
        {
          panel.IsEnabled = true;
        }

        composerGate.Release();
      }
    });
  }

  private async Task Composer()
  {
    Open("CreatePost");
    var editorLifetime = Ct;
    var editor = new Editor { Text = draft.Text, MaxLength = 500, HeightRequest = 125, FontSize = 17, Placeholder = T("ComposePlaceholder"), TextColor = Colors.White };
    var counter = TextLabel(draft.Text.Length + "/500", 12, Muted);
    editor.TextChanged += async (_, e) => await Guard(async () =>
    {
      if (editorLifetime.IsCancellationRequested)
      {
        return;
      }

      KeepMentions(draft.Mentions, e.OldTextValue ?? "", e.NewTextValue ?? "");
      draft.Text = e.NewTextValue ?? ""; counter.Text = draft.Text.Length + "/500";
      await DraftChanged();
    });
    StyleEditor(editor);
    var displayName = me?.DisplayName ?? T("You");
    var author = TextLabel(displayName, 14); author.FontAttributes = FontAttributes.Bold;
    var authorRow = new HorizontalStackLayout { Spacing = 11, Margin = new Thickness(0, 4, 0, 6), Children = { SheetAvatar(displayName, me?.AvatarUrl), author } };
    sheet.Add(authorRow);
    sheet.Add(editor);
    var meta = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
    meta.Add(TextLabel(T("MentionHint"), 11, Muted)); meta.Add(counter, 1); sheet.Add(meta);
    if (draft.Venue is { } venue)
    {
      sheet.Add(Action(venue.Name + " ×", () => Guard(async () =>
    { draft.Venue = null; await DraftChanged(); await Composer(); })));
    }

    foreach (var photo in draft.Photos.ToArray())
    {
      var local = photos.Find(p => p.Id == photo.Id);
      var row = new HorizontalStackLayout { Spacing = 8 };
      if (local is not null && File.Exists(local.Path))
      {
        row.Add(new Image { Source = local.Path, Aspect = Aspect.AspectFill, HeightRequest = 60, WidthRequest = 60 });
      }

      row.Add(TextLabel(T(photo.Status ?? "Pending")));
      if (photo.MediaId is null && local is not null)
      {
        row.Add(ComposerCommand("RetryImage", async () => { await Upload(photo, Ct); await Composer(); }));
      }
      row.Add(ComposerCommand("Remove", async () =>
      {
        draft.Photos.RemoveAll(p => p.Id == photo.Id);
        if (local is not null)
        {
          photos.Remove(local);
        }

        await store.SaveAsync("photos", photos, Ct); await DraftChanged(); DeleteLocal(local); await Composer();
      })); sheet.Add(row);
    }
    var toolbar = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) } };
    toolbar.Add(ToolButton(ComposerCommand("Photos", async () =>
    {
      var ct = Ct;
      var added = new List<DraftPhoto>();
      foreach (var path in await FeedPhotoPicker.PickAsync(store.DirectoryPath, 4 - draft.Photos.Count, ct))
      {
        ct.ThrowIfCancellationRequested(); var id = Path.GetFileNameWithoutExtension(path);
        photos.Add(new(id, path, Guid.NewGuid().ToString())); var item = new DraftPhoto(id, Status: "Pending"); draft.Photos.Add(item); added.Add(item);
      }
      await store.SaveAsync("photos", photos, ct); await DraftChanged();
      foreach (var item in added)
      {
        try { await Upload(item, ct); }
        catch when (!ct.IsCancellationRequested)
        {
          var index = draft.Photos.FindIndex(x => x.Id == item.Id);
          if (index >= 0)
          {
            draft.Photos[index] = item with { Status = "Failed" };
          }

          await store.SaveAsync("draft", draft, ct); await Composer(); throw;
        }
      }
      await Composer();
    }), "\uE3F4"));
    toolbar.Add(ToolButton(ComposerCommand("CheckIn", async () =>
    {
      var v = await Choose("SearchVenues", async q => Value(await Api.FindFeedVenuesAsync(q, null, Ct)).Items, v => v.Name);
      editorLifetime.ThrowIfCancellationRequested();
      if (v is not null) { draft.Venue = new(v.Id, v.Name); await DraftChanged(); await Composer(); }
    }), "\uE55F", Color.FromArgb("#f18e99")), 1);
    toolbar.Add(ToolButton(ComposerCommand("Emoji", () => PickEmoji(editor)), "\uE24E"), 2);
    toolbar.Add(ToolButton(ComposerCommand("Mention", async () => { await SelectPerson(editor, draft.Mentions); await DraftChanged(); }), "\uE0E6"), 3);
    sheet.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#373339") });
    sheet.Add(toolbar);
    sheet.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#373339") });
    var publish = ComposerCommand("Publish", Publish);
    publish.BackgroundColor = Accent; publish.CornerRadius = 20; publish.HeightRequest = 43; publish.FontAttributes = FontAttributes.Bold;
    bool CanSubmit() => (draft.Photos.Count > 0 || draft.Venue is not null || !string.IsNullOrWhiteSpace(editor.Text)) &&
      draft.Photos.All(p => p.MediaId.HasValue);
    publish.IsEnabled = CanSubmit();
    editor.TextChanged += (_, _) => publish.IsEnabled = CanSubmit();
    sheet.Add(publish); sheet.Add(TextLabel(T("PhotoLimits"), 11, Muted));
    if (me is null && token is not null)
    {
      try
      {
        var profile = await Api.GetOwnFeedProfileAsync(editorLifetime);
        if (!editorLifetime.IsCancellationRequested && profile.Data is { } person)
        {
          me = person; author.Text = person.DisplayName;
          authorRow.RemoveAt(0); authorRow.Insert(0, SheetAvatar(person.DisplayName, person.AvatarUrl));
        }
      }
      catch (HttpRequestException) { }
      catch (OperationCanceledException) { }
    }
  }

  private void DeleteLocal(LocalPhoto? local)
  {
    if (local is null || Path.GetDirectoryName(Path.GetFullPath(local.Path)) != Path.GetFullPath(store.DirectoryPath))
    {
      return;
    }

    File.Delete(local.Path);
  }

  private Task DraftChanged()
  {
    draft.Key = Guid.NewGuid().ToString();
    return store.SaveAsync("draft", draft, Ct);
  }

  private static async Task<TItem> Retry<TItem>(Func<Task<ApiResult<TItem>>> operation, CancellationToken ct)
  {
    for (var attempt = 0; ; attempt++)
    {
      try
      {
        var response = await operation();
        if (response.Success || attempt >= 2 || response.HttpStatus is not (408 or 429 or >= 500))
        {
          return Value(response);
        }
      }
      catch (HttpRequestException) when (attempt < 2) { }
      catch (OperationCanceledException) when (!ct.IsCancellationRequested && attempt < 2) { }
      await Task.Delay(TimeSpan.FromMilliseconds(500 * (1 << attempt)), ct);
    }
  }

  private async Task<Guid> Upload(DraftPhoto item, CancellationToken ct)
  {
    if (item.MediaId is { } uploaded)
    {
      if (item.Status == "Failed")
      {
        throw new InvalidDataException("PublishFailed");
      }

      return uploaded;
    }
    var local = photos.Find(x => x.Id == item.Id) ?? throw new InvalidDataException("Unavailable");
    if (Path.GetDirectoryName(Path.GetFullPath(local.Path)) != Path.GetFullPath(store.DirectoryPath) || !File.Exists(local.Path))
    {
      throw new InvalidDataException("Unavailable");
    }

    var length = new FileInfo(local.Path).Length;
    if (local.MediaId is null)
    {
      var session = await Retry(() => Api.CreateMediaUploadAsync(new(item.Id + ".jpg", "image/jpeg", length), local.Key, ct), ct);
      await Retry(async () =>
      {
        using var content = new StreamContent(File.OpenRead(local.Path));
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg"); content.Headers.ContentLength = length;
        return await Api.UploadFeedMediaAsync(session.MediaId, content, ct);
      }, ct);
      ct.ThrowIfCancellationRequested();
      var index = photos.FindIndex(p => p.Id == item.Id);
      if (index < 0)
      {
        throw new InvalidDataException("Unavailable");
      }

      local = local with { MediaId = session.MediaId };
      photos[index] = local; await store.SaveAsync("photos", photos, ct);
    }
    var status = await Retry(() => Api.CompleteFeedMediaAsync(local.MediaId.Value, ct), ct);
    ct.ThrowIfCancellationRequested(); var i = draft.Photos.FindIndex(p => p.Id == item.Id);
    if (i < 0)
    {
      throw new InvalidDataException("Unavailable");
    }

    draft.Photos[i] = item with { MediaId = status.MediaId, Status = status.Status };
    await store.SaveAsync("draft", draft, ct);
    return status.MediaId;
  }

  private async Task Publish()
  {
    var ct = Ct;
    var panel = sheet;
    try
    {
      panel.IsEnabled = false;
      if (string.IsNullOrWhiteSpace(draft.Text) && draft.Photos.Count == 0 && draft.Venue is null)
      {
        return;
      }

      var ids = new List<Guid>();
      foreach (var p in draft.Photos.ToArray())
      {
        ids.Add(await Upload(p, ct));
      }

      var request = new CreateFeedPost(draft.Text, draft.Venue?.Id, ids.ToArray(), draft.Mentions.ToArray());
      var key = draft.Key;
      await store.SaveAsync("draft", draft, ct);
      var result = await Retry(() => Api.PublishFeedPostAsync(request, key, ct), ct);
      ct.ThrowIfCancellationRequested();
      if (!pending.Any(p => p.PostId == result.PostId))
      {
        pending.Add(new(result.PostId, result.Status, result.Version, draft.Text, result.Retryable));
      }

      await store.SaveAsync("pending", pending, ct);
      var oldPhotos = photos.ToArray(); photos.Clear(); draft = new();
      await store.SaveAsync("photos", photos, ct); await store.SaveAsync("draft", draft, ct);
      foreach (var photo in oldPhotos)
      {
        DeleteLocal(photo);
      }

      Close(); RenderPending();
    }
    finally { panel.IsEnabled = true; }
  }

  private void RenderPending()
  {
    FeedHeader.Clear();
    if (model.Saved)
    {
      FeedHeader.Add(TextLabel(T("SavedPosts"), 20));
    }

    foreach (var p in pending.Where(p => p.Status is not ("Published" or "Deleted")))
    {
      FeedHeader.Add(TextLabel(T(p.Status == "Failed" ? "PublishFailed" : "Processing") + "  " + p.Text));
      if (p.Status != "Failed")
      {
        continue;
      }

      if (p.Retryable)
      {
        FeedHeader.Add(Command("Retry", async () =>
      {
        var state = Value(await Api.RetryFeedPostAsync(p.PostId, new(p.Version), Ct));
        var i = pending.FindIndex(x => x.PostId == p.PostId);
        if (i >= 0)
        {
          pending[i] = p with { Status = state.Status, Version = state.Version, Retryable = state.Retryable };
        }

        await store.SaveAsync("pending", pending, Ct); RenderPending();
      }));
      }

      FeedHeader.Add(Command("Delete", async () =>
      {
        if (!await DisplayAlertAsync(T("Delete"), T("DeleteConfirm"), T("Delete"), T("Cancel")))
        {
          return;
        }

        Value(await Api.DeleteFeedPostAsync(p.PostId, p.Version, Ct)); pending.RemoveAll(x => x.PostId == p.PostId);
        await store.SaveAsync("pending", pending, Ct); RenderPending();
      }));
    }
  }

  private async Task PollAsync(CancellationToken visibility)
  {
    using var linked = CancellationTokenSource.CreateLinkedTokenSource(visibility, Ct);
    var ct = linked.Token;
    try
    {
      var tick = 0;
      while (!ct.IsCancellationRequested)
      {
        try
        {
          if (token is not null && tick++ % 6 == 0)
          {
            var notices = await Api.GetFeedNotificationsAsync(null, ct);
            if (notices.Success)
            {
              ActivityDot.IsVisible = notices.Data!.UnreadCount > 0;
            }
          }
          var changed = false;
          foreach (var p in pending.ToArray())
          {
            var result = await Api.GetFeedPostStatusAsync(p.PostId, ct);
            ct.ThrowIfCancellationRequested();
            if (!result.Success || result.Data is not { } status)
            {
              continue;
            }

            var index = pending.IndexOf(p); if (index < 0)
            {
              continue;
            }

            if (status.Status is "Published" or "Deleted")
            {
              if (status.Status == "Published" && !model.Saved && model.Mode == "all" && string.IsNullOrEmpty(model.Query))
              {
                var post = await Api.GetFeedPostAsync(p.PostId, ct);
                ct.ThrowIfCancellationRequested(); if (post.Success && post.Data is not null)
                {
                  model.Prepend(post.Data);
                }
              }
              pending.Remove(p); changed = true;
            }
            else if (status.Version != p.Version || status.Status != p.Status)
            { pending[index] = p with { Status = status.Status, Version = status.Version, Retryable = status.Retryable }; changed = true; }
          }
          if (changed) { await store.SaveAsync("pending", pending, ct); RenderPending(); }
          foreach (var item in draft.Photos.Where(p => p.MediaId.HasValue && p.Status is not ("Ready" or "Failed")).ToArray())
          {
            var media = await Api.GetFeedMediaStatusAsync(item.MediaId!.Value, ct);
            ct.ThrowIfCancellationRequested();
            var index = draft.Photos.IndexOf(item);
            if (!media.Success || media.Data is null || media.Data.Status == item.Status || index < 0)
            {
              continue;
            }

            draft.Photos[index] = item with { Status = media.Data.Status };
            await store.SaveAsync("draft", draft, ct);
          }
        }
        catch (HttpRequestException) { }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        await Task.Delay(TimeSpan.FromSeconds(3), ct);
      }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
  }
}
