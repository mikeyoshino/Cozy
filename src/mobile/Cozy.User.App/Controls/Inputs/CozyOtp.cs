namespace Cozy.User.App.Controls.Inputs;

public sealed class CozyOtp : CozyField
{
  public CozyOtp()
  {
    Editor.Keyboard = Keyboard.Numeric;
    MaxLength = 6;
    Autofill = CozyAutofillIntent.OneTimeCode;
  }
}
