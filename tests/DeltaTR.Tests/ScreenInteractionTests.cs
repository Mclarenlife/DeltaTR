using DeltaTR.Hardware.Moza;

internal static class ScreenInteractionTests
{
    public static void Gestures()
    {
        static void Equal(ButtonGesture expected, ButtonGesture actual) { if (actual != expected) throw new Exception($"Expected {expected}; got {actual}"); }
        var gesture = new ScreenButtonGesture();
        ButtonGesture Tick(bool? down, int ms) => gesture.Update(down, TimeSpan.FromMilliseconds(ms));
        Equal(ButtonGesture.None, Tick(true, 0)); Equal(ButtonGesture.None, Tick(false, 10));
        Tick(true, 20); Equal(ButtonGesture.Tap, Tick(false, 200)); Equal(ButtonGesture.None, Tick(false, 210));
        Tick(true, 300); Equal(ButtonGesture.None, Tick(true, 799)); Equal(ButtonGesture.HoldStart, Tick(true, 800));
        Equal(ButtonGesture.None, Tick(true, 1200)); Equal(ButtonGesture.HoldEnd, Tick(false, 1400));
        Tick(true, 2000); Equal(ButtonGesture.HoldStart, Tick(true, 2500)); Equal(ButtonGesture.Cancel, Tick(null, 2510));
        Equal(ButtonGesture.None, Tick(true, 2600)); Equal(ButtonGesture.None, Tick(false, 2610));
        Tick(true, 2700); Equal(ButtonGesture.None, Tick(false, 3500)); // A stalled poll cannot turn a long hold into a tap.
    }
    public static void DoubleTap()
    {
        var gesture = new ScreenButtonGesture();
        ButtonGesture Tick(bool? down, int ms) => gesture.Update(down, TimeSpan.FromMilliseconds(ms), true);
        static void Equal(ButtonGesture expected, ButtonGesture actual)
        { if (actual != expected) throw new Exception($"Expected {expected}; got {actual}"); }
        Tick(false, 0); Tick(true, 20);
        Equal(ButtonGesture.None, Tick(false, 100));
        Equal(ButtonGesture.None, Tick(true, 250));
        Equal(ButtonGesture.DoubleTap, Tick(false, 320));
        Equal(ButtonGesture.None, Tick(false, 700));
        Tick(true, 800); Tick(false, 870);
        Equal(ButtonGesture.None, Tick(false, 1190));
        Equal(ButtonGesture.Tap, Tick(false, 1195));
        Tick(true, 1300); Tick(false, 1380); Tick(true, 1500);
        Equal(ButtonGesture.HoldStart, Tick(true, 2000));
        Equal(ButtonGesture.HoldEnd, Tick(false, 2100));
        Equal(ButtonGesture.None, Tick(false, 2500)); // Tap then hold produces only a hold.
        Tick(true, 2600); Tick(false, 2650);
        Equal(ButtonGesture.Cancel, Tick(null, 2700));
        Equal(ButtonGesture.None, Tick(false, 3100)); // Lost device discards queued tap.
        Tick(true, 3200); Tick(false, 3250); Tick(true, 3300);
        Equal(ButtonGesture.None, Tick(false, 4100)); // Stalled poll never sends a double click.
        Equal(ButtonGesture.None, Tick(false, 4500));
        var rows = WheelScreen.EncodeRows(new("listen", "无需唤醒词", Style: "ai"), TimeSpan.Zero);
        if (!rows[0].StartsWith("listen|104|无需唤醒词")) throw new Exception("AI mode bit lost");
    }
    public static void Presentation()
    {
        static void Check(bool condition) { if (!condition) throw new Exception("Screen ownership policy failed"); }
        var state = new ScreenPresentation();
        Check(!state.Show(true, false, 0));
        Check(state.Show(true, true, 1)); // Automatic task appears temporarily.
        Check(!state.Show(true, false, 1));
        state.Toggle(false, 1); Check(state.Pinned && state.Show(false, false, 1));
        Check(state.Show(true, false, 2)); // Finishing an alert cannot hide a manually pinned page.
        state.Toggle(true, 2); Check(!state.Show(true, true, 2)); // Dismiss the current alert.
        Check(state.Show(true, true, 3)); // The next event can appear.
        state.BeginVoice(); Check(state.Show(false, false, 3));
        state.Reset(); Check(!state.Show(false, true, 4));
    }
}
