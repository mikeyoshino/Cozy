namespace Cozy.User.App.Features.Feed;

using Cozy.Contracts.Features.Feed.V2;
using Cozy.Mobile.Shared;
using static FeedViewModel;

public sealed class FeedCard : ContentView
{
  private Guid? galleryPost;
  private string? galleryKey;
  private CarouselView? retainedGallery;

  internal static readonly Color Accent = Color.FromArgb("#ff4555");
  internal static readonly Color Muted = Color.FromArgb("#bba7b8");
  internal static Label TextLabel(string text, double size = 14, Color? color = null) =>
    new() { Text = text, FontSize = size, TextColor = color ?? Colors.White, VerticalTextAlignment = TextAlignment.Center };
  internal static Button Action(string text, Func<Task> action, string? description = null)
  {
    var button = new Button
    {
      Text = text,
      TextColor = Colors.White,
      BackgroundColor = Colors.Transparent,
      MinimumHeightRequest = 38,
      MinimumWidthRequest = 32,
      Padding = new Thickness(6, 2),
      FontSize = 14
    };
    SemanticProperties.SetDescription(button, description ?? text);
    button.Clicked += async (_, _) =>
    {
      if (!button.IsEnabled)
      {
        return;
      }

      button.IsEnabled = false;
      try { await action(); } finally { button.IsEnabled = true; }
    };
    return button;
  }

  private FeedPage? Owner
  {
    get { Element? parent = this; while (parent is not null && parent is not FeedPage) { parent = parent.Parent; } return parent as FeedPage ?? Shell.Current.Navigation.NavigationStack.OfType<FeedPage>().LastOrDefault(); }
  }

  internal static ImageSource? Photo(string? path)
  {
    if (string.IsNullOrWhiteSpace(path) || !Uri.TryCreate(new Uri(ServiceHelper.Get<MobileOptions>().BaseUrl), path, out var url)
        || url.Scheme is not ("http" or "https"))
    {
      return null;
    }

    var apiUri = new Uri(ServiceHelper.Get<MobileOptions>().BaseUrl);
    if (url.GetLeftPart(UriPartial.Authority) == apiUri.GetLeftPart(UriPartial.Authority) &&
        (url.AbsolutePath.StartsWith("/api/v2/media/", StringComparison.Ordinal) || url.AbsolutePath.StartsWith("/media/artists/", StringComparison.Ordinal)))
    {
      var api = ServiceHelper.Get<Cozy.Mobile.Core.Api.ICozyApi>();
      return ImageSource.FromStream(ct => api.OpenFeedImageAsync(url.PathAndQuery, ct));
    }
    return new UriImageSource { Uri = url, CachingEnabled = false };
  }

  protected override void OnBindingContextChanged()
  {
    base.OnBindingContextChanged();
    if (BindingContext is not PostDetails post)
    {
      ForgetGallery();
      ReplaceCardContent(null);
      return;
    }
    Task Run(Func<FeedPage, Task> action) => Owner is { } p ? p.Guard(() => action(p)) : Task.CompletedTask;
    var stack = new VerticalStackLayout { Spacing = 0, Padding = new Thickness(17, 10, 17, 14) };
    var header = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 12, MinimumHeightRequest = 40, Margin = new Thickness(0, 0, 0, 14) };
    var avatar = Action(string.Concat(post.Author.DisplayName.Take(2)), () => Run(p => p.Profile(post.Author.Id)));
    avatar.WidthRequest = 39; avatar.HeightRequest = 39; avatar.BorderWidth = 1; avatar.BorderColor = Color.FromArgb("#963e4b"); avatar.BackgroundColor = Color.FromArgb("#5c3248"); avatar.CornerRadius = 21;
    if (Photo(post.Author.AvatarUrl) is { } avatarSource)
    {
      var face = new Border
      {
        WidthRequest = 39,
        HeightRequest = 39,
        Stroke = Color.FromArgb("#963e4b"),
        StrokeThickness = 1,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 21 },
        Content = new Image { Source = avatarSource, Aspect = Aspect.AspectFill }
      };
      Tap(face, () => Run(p => p.Profile(post.Author.Id))); header.Add(face);
    }
    else
    {
      header.Add(avatar);
    }

    var names = new VerticalStackLayout { Spacing = 2, HorizontalOptions = LayoutOptions.Start };
    var name = TextLabel(post.Author.DisplayName, 13); name.FontAttributes = FontAttributes.Bold;
    Tap(name, () => Run(p => p.Profile(post.Author.Id)));
    names.Add(name);
    var meta = TextLabel(post.Venue?.Name ?? T("Everyone"), 12, Muted);
    var location = new HorizontalStackLayout { Spacing = 4, Children = { new FeedIcon(post.Venue is null ? "Everyone" : "Radar", Color.FromArgb("#ff6873"), 12), meta } };
    if (post.Venue is { } venue)
    {
      Tap(location, () => Run(p => p.Venue(venue)));
    }

    names.Add(location); header.Add(names, 1);
    header.Add(Action("•••", () => Run(p => p.Options(post)), T("More")), 2); stack.Add(header);
    if (post.Media.Count > 0)
    {
      var key = string.Join("|", post.Media.SelectMany(media => media.Variants).Select(variant => variant.Url));
      var carousel = galleryPost == post.Id && galleryKey == key && retainedGallery is not null ? retainedGallery : Gallery(post, false);
      if (carousel.Parent is Layout previousLayout)
      {
        previousLayout.Remove(carousel);
      }
      galleryPost = post.Id;
      galleryKey = key;
      var newGallery = retainedGallery != carousel;
      retainedGallery = carousel;
      carousel.Margin = new Thickness(-17, 0);
      if (newGallery)
      {
        carousel.SizeChanged += (_, _) =>
      {
        if (carousel.Width > 0 && Math.Abs(carousel.HeightRequest - carousel.Width * 1.25) > 1)
        {
          carousel.HeightRequest = carousel.Width * 1.25;
        }
      };
      }

      carousel.GestureRecognizers.Clear();
      Tap(carousel, () => Run(p => p.ShowGallery(post, carousel.Position)));
      stack.Add(carousel);
    }
    else
    {
      ForgetGallery();
    }
    var ink = Color.FromArgb("#9d96a2");
    var actions = new Grid
    {
      HeightRequest = 35,
      // The archived header/actions margins collapse when there is no intervening media.
      Margin = new Thickness(0, post.Media.Count > 0 ? 14 : 0, 0, 0),
      ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }
    };
    actions.Add(IconAction("Like", post.Liked ? Color.FromArgb("#ff4b59") : ink, T(post.Liked ? "Unlike" : "Like"),
      () => Run(p => p.Like(post)), fill: post.Liked));
    var likes = Action(post.LikeCount == 0 ? T("Like") : post.LikeCount.ToString(), () => Run(p => p.Likers(post)), T("Likes"));
    likes.MinimumWidthRequest = 23; likes.MinimumHeightRequest = 0; likes.Padding = 0;
    likes.FontSize = 13; likes.TextColor = ink; likes.Margin = new Thickness(3, 0, 19, 0); actions.Add(likes, 1);
    actions.Add(IconAction("Comments", ink, T("Comments"), () => Run(p => p.Comments(post)),
      post.CommentCount == 0 ? T("Reply") : post.CommentCount.ToString()), 2);
    actions.Add(IconAction("Saved", post.Saved ? Color.FromArgb("#ff929c") : ink, T(post.Saved ? "Unsave" : "Save"),
      () => Run(p => p.Save(post))), 4);
    stack.Add(actions);
    if (post.LikePreview?.FirstOrDefault() is { } liker && post.LikeCount > 0)
    {
      var line = new HorizontalStackLayout { Spacing = 9, Margin = new Thickness(0, 10, 0, 8) };
      var faces = new HorizontalStackLayout { Spacing = -4 };
      foreach (var person in post.LikePreview.Take(3))
      {
        var initials = TextLabel(string.Concat(person.DisplayName.Take(2)), 10); initials.HorizontalTextAlignment = TextAlignment.Center;
        var face = new Border
        {
          HeightRequest = 22,
          WidthRequest = 22,
          StrokeThickness = 2,
          Stroke = Color.FromArgb("#111112"),
          BackgroundColor = Color.FromArgb("#613747"),
          StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 11 },
          Content = Photo(person.AvatarUrl) is { } photo ? new Image { Source = photo, Aspect = Aspect.AspectFill } : initials
        };
        faces.Add(face);
      }
      line.Add(faces);
      var preview = TextLabel("", 12, Color.FromArgb("#c2b9c4"));
      preview.FormattedText = new FormattedString
      {
        Spans = {
        new Span { Text = T("LikedBy") + " " }, new Span { Text = liker.DisplayName, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#e8e0ea") },
        new Span { Text = post.LikeCount > 1 ? " " + T("AndOthers") : "" } }
      };
      line.Add(preview); Tap(line, () => Run(p => p.Likers(post))); stack.Add(line);
    }
    if (!string.IsNullOrEmpty(post.Text))
    {
      var caption = TextLabel("", 14, Color.FromArgb("#e5e0e5"));
      caption.LineHeight = 1.3; caption.Margin = new Thickness(0, 4, 0, 5);
      caption.FormattedText = RichText(post.Text, post.Mentions, id => Run(p => p.Profile(id)), post.Author.DisplayName + " ");
      stack.Add(caption);
    }
    if (post.CommentPreview is { } comment)
    {
      var preview = TextLabel("", 12, Color.FromArgb("#88818d")); preview.Margin = new Thickness(0, 5, 0, 0);
      preview.FormattedText = new FormattedString
      {
        Spans = { new Span { Text = comment.Author.DisplayName + " ",
        FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#bcb2c3") }, new Span { Text = comment.Text } }
      };
      Tap(preview, () => Run(p => p.Comments(post))); stack.Add(preview);
    }
    var timestamp = TextLabel(post.PublishedAt?.ToLocalTime().ToString("d MMM HH:mm") ?? T("Processing"), 11, Color.FromArgb("#77717e"));
    timestamp.Margin = new Thickness(0, 9, 0, 14); stack.Add(timestamp);
    stack.Add(new BoxView { HeightRequest = 1, Margin = new Thickness(-17, 0), Color = Color.FromArgb("#12ffffff") });
    ReplaceCardContent(stack);
  }

  private void ForgetGallery()
  {
    retainedGallery = null;
    galleryPost = null;
    galleryKey = null;
  }

  private void ReplaceCardContent(View? replacement)
  {
    var discarded = Content;
    Content = replacement;
    // A reused gallery has already moved to the replacement tree. Only discarded
    // descendants release their native handlers when this CollectionView cell rebinds.
    discarded?.DisconnectHandlers();
  }

  private static Grid IconAction(string symbol, Color color, string description, Func<Task> action, string? count = null, bool fill = false)
  {
    var grid = new Grid { HeightRequest = 35 };
    var visuals = new HorizontalStackLayout { Spacing = 7, InputTransparent = true, VerticalOptions = LayoutOptions.Center };
    visuals.Add(new FeedIcon(symbol, color, 26, fill));
    if (count is not null)
    {
      visuals.Add(TextLabel(count, 13, color));
    }

    grid.Add(visuals);
    var hit = Action("", action, description);
    hit.MinimumWidthRequest = hit.MinimumHeightRequest = 0; hit.Padding = 0; hit.BorderWidth = 0;
    grid.Add(hit); return grid;
  }

  internal static FormattedString RichText(string text, IReadOnlyList<MentionInput> mentions, Func<Guid, Task> profile, string? prefix = null)
  {
    var formatted = new FormattedString();
    if (prefix is not null)
    {
      formatted.Spans.Add(new Span { Text = prefix, FontAttributes = FontAttributes.Bold });
    }

    var start = 0;
    foreach (var m in mentions.OrderBy(m => m.Start))
    {
      if (m.Start < start || m.Length <= 0 || m.Start > text.Length - m.Length)
      {
        continue;
      }

      formatted.Spans.Add(new Span { Text = text[start..m.Start] });
      var span = new Span { Text = text.Substring(m.Start, m.Length), TextColor = Accent };
      var tap = new TapGestureRecognizer(); tap.Tapped += async (_, _) => await profile(m.UserId); span.GestureRecognizers.Add(tap);
      formatted.Spans.Add(span); start = m.Start + m.Length;
    }
    formatted.Spans.Add(new Span { Text = text[start..] });
    return formatted;
  }

  internal static FeedVariant? PrimaryVariant(FeedMedia? media) =>
    media?.Variants.FirstOrDefault(x => x.Type.Equals("medium", StringComparison.OrdinalIgnoreCase)) ?? media?.Variants.MaxBy(x => x.Width);

  internal static CarouselView Gallery(PostDetails post, bool large)
  {
    var variants = post.Media.Select(m => large ? m.Variants.MaxBy(x => x.Width) :
      PrimaryVariant(m));
    return new CarouselView
    {
      HeightRequest = large ? 420 : 250,
      Loop = false,
      ItemsSource = variants.Select(v => Photo(v?.Url)).ToList(),
      ItemTemplate = new DataTemplate(() =>
      {
        var image = new Image { Aspect = large ? Aspect.AspectFit : Aspect.AspectFill };
        image.SetBinding(Image.SourceProperty, "."); return image;
      })
    };
  }

  private static void Tap(View view, Func<Task> action)
  {
    var tap = new TapGestureRecognizer(); tap.Tapped += async (_, _) => await action(); view.GestureRecognizers.Add(tap);
  }
}
