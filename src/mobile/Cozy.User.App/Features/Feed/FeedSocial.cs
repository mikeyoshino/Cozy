namespace Cozy.User.App.Features.Feed;

using Cozy.Contracts.Features.Feed.V2;
using Cozy.Mobile.Core.Api;
using static FeedCard;
using static FeedViewModel;

public partial class FeedPage
{
  private async Task PageRows<TItem>(VerticalStackLayout target, Func<string?, Task<CursorPage<TItem>>> fetch, Func<TItem, View> row, string empty)
  {
    string? cursor = null;
    Button? more = null;
    async Task Load()
    {
      var page = await fetch(cursor);
      if (more is not null)
      {
        target.Remove(more);
      }

      if (page.Items.Count == 0 && cursor is null)
      {
        target.Add(TextLabel(T(empty), 14, Muted));
      }

      foreach (var item in page.Items)
      {
        target.Add(row(item));
      }

      if (page.HasMore && page.NextCursor is not null && page.NextCursor != cursor)
      {
        cursor = page.NextCursor; more = Command("LoadMore", Load); target.Add(more);
      }
    }
    await Load();
  }

  internal async Task Likers(PostDetails post)
  {
    Open("Likes");
    await PageRows(sheet, async cursor => Value(await Api.GetFeedLikesAsync(post.Id, cursor, Ct)),
      p => Action(p.DisplayName, () => Guard(() => Profile(p.Id))), "NoResults");
  }

  internal async Task Profile(Guid id)
  {
    var p = Value(await Api.GetFeedProfileAsync(id, Ct));
    Open("Profile");
    sheet.Add(TextLabel(p.DisplayName, 22)); sheet.Add(TextLabel("@" + p.Handle, 14, Muted));
    if (!string.IsNullOrEmpty(p.Bio))
    {
      sheet.Add(TextLabel(p.Bio));
    }

    var count = TextLabel(p.FollowerCount + " " + T("Followers")); sheet.Add(count);
    if (token is not null && me is null)
    {
      me = Value(await Api.GetOwnFeedProfileAsync(Ct));
    }

    if (p.Id == me?.Id)
    {
      sheet.Add(Command("Account", () => Shell.Current.GoToAsync("//profile")));
    }
    else
    {
      var following = p.Following; Button? follow = null;
      follow = Command(following ? "Following" : "Follow", async () =>
      {
        var state = Value(await Api.SetFeedFollowAsync(id, !following, Ct));
        following = state.Following; follow!.Text = T(following ? "Following" : "Follow");
        count.Text = state.FollowerCount + " " + T("Followers");
      });
      sheet.Add(follow);
    }
    await PageRows(sheet, async c => Value(await Api.GetFeedProfilePostsAsync(id, c, Ct)), post => new FeedCard { BindingContext = post }, "EmptyFeed");
  }

  internal async Task Comments(PostDetails post, CommentDetails? root = null)
  {
    Open(root is null ? "Comments" : "ViewReplies");
    var target = sheet;
    if (root is not null)
    {
      target.Add(TextLabel(root.Author.DisplayName + "  " + root.Text));
    }

    var footer = sheetFooter;
    footer.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#303034") });
    var editor = new Editor { MaxLength = 280, FontSize = 13, HeightRequest = 40, Placeholder = T("ReplyPlaceholder"), TextColor = Colors.White };
    StyleEditor(editor);
    var quickEmoji = new Grid { ColumnSpacing = 0, Margin = new Thickness(0, 5, 0, 0) };
    int column = 0;
    foreach (var emoji in new[] { "❤️", "🙌", "🔥", "👏", "😍", "🥂", "✨", "🫶" })
    {
      quickEmoji.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
      var button = Action(emoji, () => { InsertAtCaret(editor, emoji); return Task.CompletedTask; });
      button.FontSize = 22; button.Padding = 0; button.MinimumWidthRequest = 0;
      quickEmoji.Add(button, column++);
    }
    footer.Add(quickEmoji);
    footer.Add(new Border
    {
      Stroke = Color.FromArgb("#38383d"),
      BackgroundColor = Color.FromArgb("#18181c"),
      StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 23 },
      Padding = new Thickness(14, 2),
      Content = editor
    });
    var tools = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 6 };
    footer.Add(tools);
    tools.Add(ToolButton(Command("Emoji", () => PickEmoji(editor)), "\uE24E"));
    var mentions = new List<MentionInput>();
    var key = Guid.NewGuid().ToString(); var lastText = "";
    editor.TextChanged += (_, e) =>
    {
      KeepMentions(mentions, e.OldTextValue ?? "", e.NewTextValue ?? "");
      if (lastText != e.NewTextValue)
      {
        key = Guid.NewGuid().ToString();
      }

      lastText = e.NewTextValue;
    };
    tools.Add(ToolButton(Command("Mention", () => SelectPerson(editor, mentions)), "\uE0E6"), 1);
    var send = Command("Send", async () =>
    {
      if (string.IsNullOrWhiteSpace(editor.Text))
      {
        return;
      }

      Value(await Api.AddFeedCommentAsync(post.Id, new(editor.Text, root?.Id, mentions.ToArray()), key, Ct));
      var updated = Value(await Api.GetFeedPostAsync(post.Id, Ct)); model.Replace(updated);
      await Comments(updated, root);
    });
    send.CornerRadius = 18; send.HeightRequest = 35; send.FontSize = 12; send.Padding = new Thickness(16, 1);
    send.FontAttributes = FontAttributes.Bold; send.BackgroundColor = Accent; send.IsEnabled = false;
    editor.TextChanged += (_, e) => send.IsEnabled = !string.IsNullOrWhiteSpace(e.NewTextValue);
    tools.Add(send, 3);
    await PageRows(target, async cursor => Value(root is null ? await Api.GetFeedCommentsAsync(post.Id, cursor, Ct) :
      await Api.GetFeedRepliesAsync(root.Id, cursor, Ct)), comment =>
    {
      var row = new Grid
      {
        ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
        ColumnSpacing = 10,
        Padding = new Thickness(0, 10)
      };
      var avatar = SheetAvatar(comment.Author.DisplayName, comment.Author.AvatarUrl);
      avatar.VerticalOptions = LayoutOptions.Start;
      var personTap = new TapGestureRecognizer();
      personTap.Tapped += async (_, _) => await Guard(() => Profile(comment.Author.Id));
      avatar.GestureRecognizers.Add(personTap);
      SemanticProperties.SetDescription(avatar, comment.Author.DisplayName);
      row.Add(avatar);
      var content = new VerticalStackLayout { Spacing = 3 };
      var author = Action(comment.Author.DisplayName, () => Guard(() => Profile(comment.Author.Id)));
      author.FontAttributes = FontAttributes.Bold; author.FontSize = 13; author.Padding = 0;
      author.MinimumHeightRequest = 0; author.HorizontalOptions = LayoutOptions.Start;
      content.Add(author);
      var copy = TextLabel("", 14, Color.FromArgb("#efebf1"));
      copy.FormattedText = RichText(comment.Text, comment.Mentions, id => Guard(() => Profile(id)));
      content.Add(copy);
      var meta = new HorizontalStackLayout { Spacing = 10, Margin = new Thickness(0, 4, 0, 0) };
      meta.Add(TextLabel(comment.CreatedAt.ToLocalTime().ToString("d MMM HH:mm"), 11, Muted));
      if (root is null)
      {
        var reply = Action(T("Reply") + (comment.ReplyCount > 0 ? " " + comment.ReplyCount : ""), () => Guard(() => Comments(post, comment)));
        reply.FontSize = 12; reply.MinimumHeightRequest = 0; reply.Padding = 0; reply.TextColor = Muted; meta.Add(reply);
      }
      content.Add(meta); row.Add(content, 1);
      var liked = comment.Liked;
      Button? like = null;
      string Reaction(int count) => (liked ? "\u2665" : "\u2661") + (count > 0 ? "\n" + count : "");
      like = Action(Reaction(comment.LikeCount), () => Guard(async () =>
      {
        var state = Value(await Api.SetFeedCommentLikeAsync(comment.Id, !liked, Ct)); liked = state.Liked;
        like!.Text = Reaction(state.LikeCount); like.TextColor = liked ? Accent : Muted;
      }), T(liked ? "Unlike" : "Like"));
      like.TextColor = liked ? Accent : Muted; like.FontSize = 17; like.Padding = 0;
      row.Add(like, 2); return row;
    }, "EmptyComments");
  }

  private static void KeepMentions(List<MentionInput> mentions, string before, string after)
  {
    var prefix = 0;
    while (prefix < Math.Min(before.Length, after.Length) && before[prefix] == after[prefix])
    {
      prefix++;
    }

    var suffix = 0;
    while (suffix < Math.Min(before.Length, after.Length) - prefix && before[^(suffix + 1)] == after[^(suffix + 1)])
    {
      suffix++;
    }

    for (var i = mentions.Count - 1; i >= 0; i--)
    {
      var m = mentions[i];
      if (m.Start + m.Length <= prefix)
      {
        continue;
      }

      if (m.Start >= before.Length - suffix)
      {
        mentions[i] = m with { Start = m.Start + after.Length - before.Length };
      }
      else
      {
        mentions.RemoveAt(i);
      }
    }
  }

  private static int InsertAtCaret(Editor editor, string value)
  {
    var previous = editor.Text ?? "";
    var at = Math.Clamp(editor.CursorPosition, 0, previous.Length);
    var selection = Math.Clamp(editor.SelectionLength, 0, previous.Length - at);
    if (previous.Length - selection + value.Length > editor.MaxLength)
    {
      return -1;
    }

    editor.Text = previous.Remove(at, selection).Insert(at, value);
    editor.CursorPosition = at + value.Length;
    return at;
  }

  private async Task PickEmoji(Editor editor)
  {
    var ct = Ct;
    var emoji = await DisplayActionSheetAsync(T("Emoji"), T("Cancel"), null, "❤️", "🔥", "✨", "🎶", "🥂", "🙌", "😍", "🌙", "😊", "🎉", "💃", "🫶");
    ct.ThrowIfCancellationRequested();
    if (emoji is not null && emoji != T("Cancel"))
    {
      InsertAtCaret(editor, emoji);
    }
  }

  private async Task SelectPerson(Editor editor, List<MentionInput> mentions)
  {
    var ct = Ct;
    var person = await Choose("Mention", async q => Value(await Api.FindFeedPeopleAsync(q, null, ct)).Items, p => p.DisplayName);
    ct.ThrowIfCancellationRequested();
    if (person is null)
    {
      return;
    }

    var name = "@" + person.Handle;
    var at = InsertAtCaret(editor, name + " ");
    if (at >= 0)
    {
      mentions.Add(new(person.Id, at, name.Length));
    }
  }

  private async Task<TItem?> Choose<TItem>(string label, Func<string, Task<IReadOnlyList<TItem>>> fetch, Func<TItem, string> title) where TItem : class
  {
    var q = await DisplayPromptAsync(T(label), "", T("Search"), T("Cancel"));
    if (q is null)
    {
      return null;
    }

    var items = await fetch(q);
    if (items.Count == 0) { await DisplayAlertAsync(T(label), T("NoResults"), T("Close")); return null; }
    var options = items.Select((item, i) => (i + 1) + ". " + title(item)).ToArray();
    var selected = await DisplayActionSheetAsync(T(label), T("Cancel"), null, options);
    var index = Array.IndexOf(options, selected); return index < 0 ? null : items[index];
  }

  private async Task ShowNotifications()
  {
    Open("Notifications");
    var target = sheet;
    NotificationPage? first = null;
    target.Add(Command("ReadAll", async () =>
    {
      if (first is null)
      {
        return;
      }

      Value(await Api.ReadAllFeedNotificationsAsync(new(first.Cutoff), Ct)); await ShowNotifications();
    }));
    await PageRows(target, async c =>
    {
      var page = Value(await Api.GetFeedNotificationsAsync(c, Ct)); first ??= page;
      ActivityDot.IsVisible = page.UnreadCount > 0;
      return new CursorPage<NotificationDetails>(page.Items, page.NextCursor, page.HasMore);
    }, n =>
    {
      var button = Action((n.ReadAt is null ? "● " : "") + n.Actor.DisplayName + " " + T("Notice_" + System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(n.Kind)) + "  " + n.CreatedAt.ToLocalTime().ToString("d MMM HH:mm"), () => Guard(async () =>
      {
        Value(await Api.ReadFeedNotificationAsync(n.Id, Ct));
        if (!n.Available)
        {
          throw new InvalidOperationException("Unavailable");
        }

        if (n.PostId is { } id)
        {
          var post = Value(await Api.GetFeedPostAsync(id, Ct));
          if (n.CommentId.HasValue)
          {
            await Comments(post);
          }
          else { Close(); model.Prepend(post); FeedList.ScrollTo(model.Posts.First(p => p.Id == post.Id), position: ScrollToPosition.Start); }
        }
        else
        {
          await Profile(n.Actor.Id);
        }
      }));
      return button;
    }, "EmptyNotifications");
  }
}
