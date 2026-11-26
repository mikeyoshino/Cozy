namespace Cozy.Club.Web;

public static class ArtistColors
{
  public static IReadOnlyList<string> Palette { get; } =
    Array.AsReadOnly<string>(["#8DD9B3", "#98BDF4", "#C7A0E8", "#F2BC8D", "#EC9FAC", "#ECE19A"]);

  public static bool IsValid(string? value)
  {
    return value is { Length: 7 } && value[0] == '#' && !value.AsSpan(1).ContainsAnyExcept("0123456789ABCDEFabcdef");
  }

  public static string For(Guid id, string? color)
  {
    if (IsValid(color))
    {
      return color!.ToUpperInvariant();
    }

    return Palette[id.ToByteArray()[0] % Palette.Count];
  }

  public static string Ink(string color)
  {
    if (!IsValid(color))
    {
      return "#FFFFFF";
    }

    int rgb = Convert.ToInt32(color[1..], 16);
    static double Light(int channel)
    {
      var value = channel / 255d;
      return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    var luminance = .2126 * Light(rgb >> 16) + .7152 * Light(rgb >> 8 & 255) + .0722 * Light(rgb & 255);
    return luminance > .179 ? "#000000" : "#FFFFFF";
  }
}
