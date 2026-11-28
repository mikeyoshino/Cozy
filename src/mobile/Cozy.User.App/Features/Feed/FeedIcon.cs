namespace Cozy.User.App.Features.Feed;

/// <summary>Draws the Feed's original 24-unit outline symbols on the native canvas.</summary>
internal sealed class FeedIcon : GraphicsView, IDrawable
{
  private readonly string symbol;
  private readonly bool filled;
  private Color tint;
  internal FeedIcon(string symbol, Color tint, double size, bool filled = false)
  {
    this.symbol = symbol; this.tint = tint; this.filled = filled;
    WidthRequest = HeightRequest = size; HorizontalOptions = LayoutOptions.Center; VerticalOptions = LayoutOptions.Center;
    InputTransparent = true; Drawable = this;
  }
  internal Color Tint { set { tint = value; Invalidate(); } }

  public void Draw(ICanvas canvas, RectF rect)
  {
    canvas.SaveState();
    var scale = Math.Min(rect.Width, rect.Height) / 24;
    canvas.Translate((rect.Width - 24 * scale) / 2, (rect.Height - 24 * scale) / 2);
    canvas.Scale(scale, scale);
    canvas.StrokeColor = canvas.FillColor = tint; canvas.StrokeSize = 1.6f;
    canvas.StrokeLineCap = LineCap.Round; canvas.StrokeLineJoin = LineJoin.Round;
    var path = new PathF();
    void M(float x, float y) => path.MoveTo(x, y);
    void L(float x, float y) => path.LineTo(x, y);
    void C(float a, float b, float c, float d, float x, float y) => path.CurveTo(a, b, c, d, x, y);
    switch (symbol)
    {
      case "Home":
        M(3, 10); L(12, 3); L(21, 10); L(21, 21); L(15, 21); L(15, 14); L(9, 14); L(9, 21); L(3, 21); path.Close(); break;
      case "Radar":
        M(12, 22); C(12, 22, 20, 13, 20, 8); C(20, -1, 4, -1, 4, 8); C(4, 13, 12, 22, 12, 22); path.Close(); canvas.DrawCircle(12, 8, 3); break;
      case "Saved":
        M(5, 3); L(19, 3); L(19, 22); L(12, 17); L(5, 22); path.Close(); break;
      case "Tickets":
        M(3, 5); L(21, 5); L(21, 10); C(18.3f, 10, 18.3f, 14, 21, 14); L(21, 19);
        L(3, 19); L(3, 14); C(5.7f, 14, 5.7f, 10, 3, 10); path.Close();
        M(15, 5); L(15, 8); M(15, 11); L(15, 13); M(15, 16); L(15, 19); break;
      case "You":
        canvas.DrawCircle(12, 7, 4); M(4, 22); L(4, 19); C(4, 10, 20, 10, 20, 19); L(20, 22); path.Close(); break;
      case "Like":
        M(12, 21); L(3.4f, 12.4f); C(-1.2f, 7.7f, 4.7f, 0.7f, 9.8f, 4.5f); L(12, 6.6f); L(14.1f, 4.5f);
        C(19.5f, 0.5f, 25, 7.8f, 20.6f, 12.4f); path.Close(); break;
      case "Social":
      case "Comments":
        M(21, 11); C(21, 16, 17, 20, 12, 20); L(4, 20); L(1, 22); L(3, 15);
        C(0, 2, 17, -3, 21, 9); path.Close(); break;
      case "Everyone":
        canvas.DrawCircle(12, 12, 9); canvas.DrawEllipse(8, 3, 8, 18); M(3, 12); L(21, 12); break;
    }
    if (filled)
    {
      canvas.FillPath(path);
    }

    canvas.DrawPath(path); canvas.RestoreState();
  }
}
