namespace Cozy.User.App.Features.Radar;

using CoreGraphics;
using Cozy.Mobile.Core.Map;
using Microsoft.Maui.Platform;
using MPowerKit.GoogleMaps;
using UIKit;

public partial class RadarPage
{
  private async Task SetAppleArtworkAsync(Pin pin, MapPin source, int count, string key)
  {
    UIImage? portrait = null;
    try
    {
      if (source.HasArtist && Uri.TryCreate(source.ImageUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && MapView.Handler is { } handler)
      {
        using var image = await ImageSource.FromUri(uri).GetPlatformImageAsync(handler.MauiContext!);
        if (image?.Value is UIImage value)
        {
          portrait = UIImage.FromImage(value.CGImage!);
        }
      }
      if (pin.AutomationId != key) { return; }
      var size = source.HasArtist ? 78 : 68;
      using var renderer = new UIGraphicsImageRenderer(new CGSize(size, size));
      using var artwork = renderer.CreateImage(context =>
      {
        var cg = context.CGContext;
        cg.SetFillColor(UIColor.FromRGB(44, 44, 44).CGColor);
        cg.FillEllipseInRect(new CGRect(5, 5, size - 10, size - 10));
        cg.SaveState();
        cg.AddEllipseInRect(new CGRect(7, 7, size - 14, size - 14));
        cg.Clip();
        if (portrait is not null)
        {
          var scale = Math.Max((size - 14) / portrait.Size.Width, (size - 14) / portrait.Size.Height);
          var w = portrait.Size.Width * scale; var h = portrait.Size.Height * scale;
          portrait.Draw(new CGRect((size - w) / 2, (size - h) / 2, w, h));
        }
        else
        {
          using var symbol = UIImage.GetSystemImage(source.HasArtist ? "music.mic" : "storefront");
          symbol?.ImageWithTintColor(UIColor.White, UIImageRenderingMode.AlwaysOriginal).Draw(new CGRect(size / 2 - 12, size / 2 - 12, 24, 24));
        }
        cg.RestoreState();
        cg.SetStrokeColor((_focused == source.VenueId ? UIColor.FromRGB(255, 56, 52) : UIColor.Gray).CGColor);
        cg.SetLineWidth(1);
        cg.StrokeEllipseInRect(new CGRect(1, 1, size - 2, size - 2));
        if (count > 1)
        {
          cg.SetFillColor(UIColor.FromRGB(255, 56, 52).CGColor);
          cg.FillEllipseInRect(new CGRect(size - 24, 0, 24, 24));
          using var label = new Foundation.NSString(count.ToString());
          label.DrawString(new CGPoint(size - 19, 4), new UIStringAttributes { Font = UIFont.BoldSystemFontOfSize(11), ForegroundColor = UIColor.Black });
        }
      });
      using var data = artwork.AsPNG();
      var bytes = data!.ToArray();
      pin.Icon = ImageSource.FromStream(() => new MemoryStream(bytes, false));
    }
    catch (Exception exception)
    {
      System.Diagnostics.Debug.WriteLine($"Radar image unavailable: {exception.GetType().Name}");
    }
    finally { portrait?.Dispose(); }
  }
}
