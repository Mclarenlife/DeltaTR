namespace DeltaTR.Hardware.Moza;

public enum ButtonGesture { None, Tap, DoubleTap, HoldStart, HoldEnd, Cancel }

/// <summary>One physical press produces either a tap or a hold, never both.</summary>
public sealed class ScreenButtonGesture
{
    private bool? previous;
    private bool armed, holding;
    private TimeSpan began;
    private TimeSpan? pendingTap;
    private bool secondPress;
    public ButtonGesture Update(bool? down, TimeSpan now, bool doubleTap = false)
    {
        var before = previous; previous = down;
        if (!down.HasValue)
        {
            bool cancel = before.HasValue; armed = holding = secondPress = false; pendingTap = null;
            return cancel ? ButtonGesture.Cancel : ButtonGesture.None;
        }
        if (!before.HasValue) return ButtonGesture.None; // Attach with button held: require release first.
        if (pendingTap is { } released && !secondPress && now - released > TimeSpan.FromMilliseconds(320))
        {
            pendingTap = null;
            if (down.Value && !before.Value) { armed = true; began = now; }
            return ButtonGesture.Tap;
        }
        if (down.Value && !before.Value)
        { armed = true; began = now; secondPress = pendingTap.HasValue; }
        if (!armed) return ButtonGesture.None;
        if (down.Value && !holding && now - began >= TimeSpan.FromMilliseconds(500))
        { holding = true; pendingTap = null; secondPress = false; return ButtonGesture.HoldStart; }
        if (!down.Value)
        {
            bool wasHolding = holding; armed = holding = false;
            if (wasHolding) return ButtonGesture.HoldEnd;
            if (now - began >= TimeSpan.FromMilliseconds(500))
            { pendingTap = null; secondPress = false; return ButtonGesture.None; }
            if (!doubleTap) return ButtonGesture.Tap;
            if (secondPress)
            { pendingTap = null; secondPress = false; return ButtonGesture.DoubleTap; }
            pendingTap = now;
            return ButtonGesture.None;
        }
        return ButtonGesture.None;
    }
}

/// <summary>Manual presentation persists; transient alerts return only after their display lifetime.</summary>
public sealed class ScreenPresentation
{
    public bool Pinned { get; private set; }
    private long dismissed = -1;
    public void Reset() { Pinned = false; dismissed = -1; }
    public bool Show(bool automatic, bool active, long turn) => Pinned || automatic && active && dismissed != turn;
    public void Toggle(bool visible, long turn)
    {
        Pinned = !visible;
        if (!Pinned) dismissed = turn;
    }
    public void BeginVoice() => Pinned = true;
}
