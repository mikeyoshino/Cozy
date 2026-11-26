namespace Cozy.Contracts.Club;

using System.Text.Json.Serialization;

public sealed record FloorTable(int Cell, string Label)
{
  public Guid? ObjectId { get; init; }
  public Guid? TableId { get; init; }
  // Earlier plans stored only the grid cell and label.
  public string Kind { get; init; } = "rect";
  public int? X { get; init; }
  public int? Y { get; init; }
  public int? DisplayWidth { get; init; }
  public int? DisplayHeight { get; init; }
  [JsonIgnore] public int Left => X ?? 55 + Cell % 8 * 100;
  [JsonIgnore] public int Top => Y ?? 55 + Cell / 8 * 80;
  [JsonIgnore] public bool IsTable => Kind is "rect" or "round" or "sofa";
  [JsonIgnore] public int DefaultWidth => Kind switch { "stage" => 260, "bar" => 160, "entry" or "label" => 130, "sofa" => 100, _ => 76 };
  [JsonIgnore] public int DefaultHeight => Kind is "entry" or "label" ? 35 : 64;
  [JsonIgnore] public int Width => DisplayWidth ?? DefaultWidth;
  [JsonIgnore] public int Height => DisplayHeight ?? DefaultHeight;
  [JsonIgnore] public int CanvasInset => DisplayWidth.HasValue ? 0 : 45;
  public bool HasValidPosition()
  {
    return Cell is >= 0 and < FloorPlanDetails.ObjectLimit && FloorPlanDetails.Kinds.Contains(Kind)
      && DisplayWidth.HasValue == DisplayHeight.HasValue
      && Width is > 0 and <= FloorPlanDetails.CanvasWidth && Height is > 0 and <= FloorPlanDetails.CanvasHeight
      && ((X is null && Y is null && !DisplayWidth.HasValue && Cell < 48 && Kind == "rect") ||
          (X >= CanvasInset && X <= FloorPlanDetails.CanvasWidth - CanvasInset - Width &&
           Y >= CanvasInset && Y <= FloorPlanDetails.CanvasHeight - CanvasInset - Height));
  }
}

public sealed record FloorPlanDetails(Guid Id, string Name, FloorTable[] Tables, int Version)
{
  public Guid? PlanRevisionId { get; init; }
  public const int ObjectLimit = 256;
  public const int CanvasWidth = 900;
  public const int CanvasHeight = 610;
  public static IReadOnlyList<string> Kinds { get; } = Array.AsReadOnly<string>(["rect", "round", "sofa", "stage", "bar", "entry", "label"]);
  public const int NameLimit = 80;
  public const int LabelLimit = 24;

  public bool IsValid()
  {
    return Id != Guid.Empty && Version >= 0 && ValidName(Name, NameLimit)
      && Tables is { Length: <= ObjectLimit }
      && Tables.All(table => table is not null && table.HasValidPosition() && ValidName(table.Label, LabelLimit))
      && Tables.All(table => table.ObjectId != Guid.Empty && table.TableId != Guid.Empty && (table.IsTable || table.TableId == null))
      && Tables.Where(table => table.ObjectId.HasValue).GroupBy(table => table.ObjectId).All(group => group.Count() == 1)
      && Tables.Where(table => table.TableId.HasValue).GroupBy(table => table.TableId).All(group => group.Count() == 1)
      && Tables.DistinctBy(table => table.Cell).Count() == Tables.Length
      && Tables.Select(table => table.Label.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Tables.Length;
  }

  public static bool ValidName(string? value, int limit)
  {
    return !string.IsNullOrWhiteSpace(value) && value.Length <= limit && !value.Any(char.IsControl);
  }
}
