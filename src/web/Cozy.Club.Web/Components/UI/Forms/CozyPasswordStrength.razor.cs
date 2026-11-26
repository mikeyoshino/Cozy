namespace Cozy.Club.Web.Components.UI.Forms;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

public partial class CozyPasswordStrength
{
  [Inject] private IStringLocalizer<OnboardingResource> L { get; set; } = default!;
  [Parameter] public string? Id { get; set; }
  [Parameter] public string? Password { get; set; }

  private static readonly string[] CommonPrefixes = ["password", "qwerty", "123456", "abcdefgh", "letmein", "admin"];

  private int Level
  {
    get
    {
      var value = Password;
      if (string.IsNullOrEmpty(value))
      {
        return 0;
      }

      if (value.Length < 8 || CommonPrefixes.Any(prefix => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        || value.All(c => c == value[0]))
      {
        return 1;
      }

      bool[] categories = [
        value.Any(c => char.IsLetter(c) && !char.IsUpper(c)),
        value.Any(char.IsUpper),
        value.Any(char.IsDigit),
        value.Any(c => char.IsPunctuation(c) || char.IsSymbol(c))
      ];
      var variety = categories.Count(found => found);

      if (variety < 2)
      {
        return 1;
      }

      return value.Length >= 12 && variety >= 3 ? 3 : 2;
    }
  }
}
