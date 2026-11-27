namespace Cozy.User.App.Controls.Inputs;

public sealed class CozyPhone : CozyField
{
  public CozyPhone()
  {
    Editor.Keyboard = Keyboard.Telephone;
    Autofill = CozyAutofillIntent.Phone;
  }
}
