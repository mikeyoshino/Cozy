namespace Cozy.User.App.Features.Radar;

using Android.Gms.Maps.Model;
using Android.Graphics;
using AColor = Android.Graphics.Color;
using APath = Android.Graphics.Path;
using Canvas = Android.Graphics.Canvas;
using Paint = Android.Graphics.Paint;
using RectF = Android.Graphics.RectF;

internal static class RadarMarkerArtwork
{
  private static readonly AColor Accent = AColor.Rgb(255, 56, 52);
  private static readonly AColor Ink = AColor.Rgb(239, 239, 239);

  public static BitmapDescriptor UserLocation(float density)
  {
    return Draw(28, 28, density, (canvas, paint) =>
    {
      paint.Color = AColor.Argb(24, 255, 56, 52);
      canvas.DrawCircle(14, 14, 13, paint);
      paint.Color = AColor.White;
      canvas.DrawCircle(14, 14, 6, paint);
      paint.Color = Accent;
      canvas.DrawCircle(14, 14, 4, paint);
    });
  }

  public static BitmapDescriptor Venue(RadarMarkerStyle style, float density, Bitmap? portrait)
  {
    return Draw(style.Width, style.Height, density, (canvas, paint) =>
    {
      float cx = style.Width / 2f, radius = style.Orb / 2f;
      float cy = style.Height / 2f;
      paint.SetStyle(Paint.Style.Stroke);
      paint.StrokeWidth = style.Selected ? 2 : 1;
      paint.Color = style.Selected ? Accent : AColor.Gray;
      canvas.DrawCircle(cx, cy, radius - 0.5f, paint);
      paint.SetStyle(Paint.Style.Fill);
      paint.Color = AColor.Rgb(44, 44, 44);
      canvas.DrawCircle(cx, cy, radius - 5, paint);
      if (portrait is not null)
      {
        var r = radius - 6;
        using var clip = new APath();
        clip.AddCircle(cx, cy, r, APath.Direction.Cw!);
        canvas.Save();
        canvas.ClipPath(clip);
        var side = Math.Min(portrait.Width, portrait.Height);
        var x = (portrait.Width - side) / 2;
        var y = (portrait.Height - side) / 2;
        using var crop = new Android.Graphics.Rect(x, y, x + side, y + side);
        using var target = new RectF(cx - r, cy - r, cx + r, cy + r);
        paint.Color = AColor.White;
        canvas.DrawBitmap(portrait, crop, target, paint);
        canvas.Restore();
      }
      else if (style.Artist)
      {
        Text(canvas, paint, "♫", cx, cy, 22, Ink);
      }
      else
      {
        DrawStore(canvas, paint, cx, cy, style.Orb <= 36 ? 16 : 24);
      }
      paint.SetStyle(Paint.Style.Stroke);
      paint.Color = AColor.Argb(54, 255, 255, 255);
      paint.StrokeWidth = 1;
      canvas.DrawCircle(cx, cy, radius - 5.5f, paint);
      paint.SetStyle(Paint.Style.Fill);
      if (style.Count > 1)
      {
        string count = style.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        paint.TextSize = 11;
        float width = paint.MeasureText(count) + 12;
        float left = style.Width - width;
        paint.Color = Accent;
        canvas.DrawRoundRect(left, 0, left + width, 20, 10, 10, paint);
        Text(canvas, paint, count, left + width / 2, 10, 11, AColor.Black);
      }
    });
  }

  private static void DrawStore(Canvas canvas, Paint paint, float cx, float cy, float size)
  {
    canvas.Save();
    canvas.Translate(cx - size / 2, cy - size / 2);
    canvas.Scale(size / 24, size / 24);
    using var path = new APath();
    path.MoveTo(3, 10);
    path.LineTo(5, 4);
    path.LineTo(19, 4);
    path.LineTo(21, 10);
    path.MoveTo(4, 13);
    path.LineTo(4, 20);
    path.LineTo(20, 20);
    path.LineTo(20, 13);
    path.MoveTo(3, 10);
    for (int x = 3; x < 21; x += 6)
    {
      path.CubicTo(x, 14, x + 6, 14, x + 6, 10);
    }
    path.MoveTo(9, 10);
    path.LineTo(10, 4);
    path.MoveTo(15, 10);
    path.LineTo(14, 4);
    paint.SetStyle(Paint.Style.Stroke);
    paint.StrokeWidth = 1.8f;
    paint.Color = Ink;
    canvas.DrawPath(path, paint);
    paint.SetStyle(Paint.Style.Fill);
    canvas.Restore();
  }

  private static void Text(Canvas canvas, Paint paint, string text, float x, float y, float size, AColor color)
  {
    paint.Color = color;
    paint.TextSize = size;
    paint.TextAlign = Paint.Align.Center;
    canvas.DrawText(text, x, y - (paint.Ascent() + paint.Descent()) / 2, paint);
  }

  private static BitmapDescriptor Draw(int width, int height, float density, Action<Canvas, Paint> render)
  {
    using var bitmap = Bitmap.CreateBitmap((int)Math.Ceiling(width * density), (int)Math.Ceiling(height * density), Bitmap.Config.Argb8888!)!;
    using var canvas = new Canvas(bitmap);
    using var paint = new Paint(PaintFlags.AntiAlias | PaintFlags.FilterBitmap);
    canvas.Scale(density, density);
    render(canvas, paint);
    return BitmapDescriptorFactory.FromBitmap(bitmap);
  }
}
