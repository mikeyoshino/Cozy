namespace Cozy.User.App.Controls.Inputs;

public sealed class CozyText : CozyField
{
  public CozyText() => Editor.Keyboard = Keyboard.Create(KeyboardFlags.None);
}
