namespace Cozy.Club.Web.Components.Studio.Floor;

using System.Globalization;
using Cozy.Contracts.Club;
using Microsoft.AspNetCore.Components;

public partial class FloorObjectShape
{
  [Parameter, EditorRequired] public FloorTable Item { get; set; } = default!;
  private string? Transform => Item.DisplayWidth.HasValue
    ? string.Create(CultureInfo.InvariantCulture, $"scale({(double)Item.Width / Item.DefaultWidth} {(double)Item.Height / Item.DefaultHeight})")
    : null;
}
