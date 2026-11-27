namespace Cozy.User.App.Controls.Inputs;

public sealed class CozyEmail : CozyField
{
  public CozyEmail()
  {
    Editor.Keyboard = Keyboard.Email;
    Autofill = CozyAutofillIntent.Email;
  }
}
