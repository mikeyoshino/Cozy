namespace Cozy.Mobile.Core.Social;

public sealed class ForegroundReadTracker
{
  private bool _foreground;
  public long VisibleSequence { get; private set; }
  public void SetForeground(bool foreground)
  {
    _foreground = foreground;
    if (!foreground) VisibleSequence = 0;
  }
  public void Display(long sequence, bool persisted)
  {
    if (_foreground && persisted && sequence > VisibleSequence) VisibleSequence = sequence;
  }
}
