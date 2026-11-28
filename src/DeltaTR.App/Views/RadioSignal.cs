using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeltaTR.App.Views;

/// <summary>Animated radio indicators sharing a 74-unit canvas and a phase-aware refresh timer.</summary>
public sealed class RadioSignal : FrameworkElement
{
    public static readonly DependencyProperty PhaseProperty = DependencyProperty.Register(
        nameof(Phase), typeof(string), typeof(RadioSignal), new FrameworkPropertyMetadata("idle", FrameworkPropertyMetadataOptions.AffectsRender, MotionChanged));
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(RadioSignal), new PropertyMetadata(0d, LevelChanged));
    public static readonly DependencyProperty LightThemeProperty = DependencyProperty.Register(
        nameof(LightTheme), typeof(bool), typeof(RadioSignal), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AppearanceProperty = DependencyProperty.Register(
        nameof(Appearance), typeof(string), typeof(RadioSignal), new FrameworkPropertyMetadata("studio", FrameworkPropertyMetadataOptions.AffectsRender, MotionChanged));

    public string Phase { get => (string)GetValue(PhaseProperty); set => SetValue(PhaseProperty, value); }
    public bool Listening => Phase == "listen";
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public bool LightTheme { get => (bool)GetValue(LightThemeProperty); set => SetValue(LightThemeProperty, value); }
    public string Appearance { get => (string)GetValue(AppearanceProperty); set => SetValue(AppearanceProperty, value); }

    private static readonly Point Center = new(37, 37);
    private static readonly double[] RestHeights = [5, 10, 16, 22, 14, 9, 5];
    private static readonly Geometry UpperArc = Geometry.Parse("M 13.62,23.5 A 27,27 0 0 1 34.65,10.10");
    private static readonly Palette Porcelain = new(true), Graphite = new(false);
    private static readonly DrawingGroup TachFace = CreateTachFace();
    private static readonly Pen TachOn = Stroke(Solid("#D5F17A"), 4.3);
    private static readonly Pen TachOff = Stroke(Solid("#526052"), 4.3);
    private static readonly DrawingGroup GlassFace = CreateGlassFace();
    private static readonly Pen Ripple = Stroke(Solid("#D5F6FF"), 1.15);
    private static readonly Brush Pearl = Solid("#F3F9FF");
    private static readonly Brush AiFace = Solid("#242337");
    private static readonly Pen AiEdge = Stroke(Solid("#8B82B4"), 1.2);
    private static readonly Pen AiWave = Stroke(Solid("#D9D0F4"), 1.5);
    private static readonly Pen AiGlow = Stroke(Solid("#306D65AA"), 7);
    private static readonly TimeSpan InputInterval = TimeSpan.FromMilliseconds(48);
    private static readonly TimeSpan ProcessingInterval = TimeSpan.FromMilliseconds(84);
    private readonly DispatcherTimer clock = new(DispatcherPriority.Background);
    private long lastTick;
    private double elapsed, energy;
    private bool FullMotion => SystemParameters.ClientAreaAnimation && SystemParameters.UIEffects;

    public RadioSignal()
    {
        clock.Tick += (_, _) =>
        {
            var now = Stopwatch.GetTimestamp();
            double delta = Math.Min(.15, Stopwatch.GetElapsedTime(lastTick, now).TotalSeconds);
            lastTick = now;
            elapsed += delta;
            energy += (NormalizedLevel - energy) * (1 - Math.Exp(-delta * 11));
            InvalidateVisual();
        };
        Loaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged += OnSystemPreferenceChanged;
            UpdateMotion();
        };
        Unloaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= OnSystemPreferenceChanged;
            clock.Stop();
        };
        IsVisibleChanged += (_, _) => UpdateMotion();
    }

    private double NormalizedLevel => double.IsFinite(Level) ? Math.Sqrt(Math.Clamp(Level, 0, 100) / 100d) : 0;
    private void OnSystemPreferenceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SystemParameters.ClientAreaAnimation) or nameof(SystemParameters.UIEffects))
        {
            UpdateMotion();
            InvalidateVisual();
        }
    }

    private static void MotionChanged(DependencyObject element, DependencyPropertyChangedEventArgs _) =>
        ((RadioSignal)element).UpdateMotion();

    private static void LevelChanged(DependencyObject element, DependencyPropertyChangedEventArgs _)
    {
        var dial = (RadioSignal)element;
        if (dial.Listening && !dial.clock.IsEnabled) dial.InvalidateVisual();
    }

    private void UpdateMotion()
    {
        if (!IsLoaded || !IsVisible || !FullMotion || (!Listening && Phase != "process" && Appearance != "ai"))
        {
            clock.Stop();
            elapsed = energy = 0;
            return;
        }
        clock.Interval = Listening ? InputInterval : ProcessingInterval;
        if (clock.IsEnabled) return;
        lastTick = Stopwatch.GetTimestamp();
        energy = NormalizedLevel;
        clock.Start();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size < 1) return;
        dc.PushTransform(new MatrixTransform(size / 74, 0, 0, size / 74, (ActualWidth - size) / 2, (ActualHeight - size) / 2));
        switch (Appearance)
        {
            case "apex": DrawTach(dc); break;
            case "glass": DrawGlass(dc); break;
            case "ai": DrawAi(dc); break;
            default: DrawDial(dc, LightTheme ? Porcelain : Graphite); break;
        }
        dc.Pop();
    }

    private void DrawAi(DrawingContext dc)
    {
        dc.DrawEllipse(AiFace, AiEdge, Center, 30, 30);
        for (int line = 0; line < 3; line++)
        {
            var curve = new StreamGeometry();
            using (var path = curve.Open())
            {
                for (int i = 0; i <= 48; i++)
                {
                    double x = 13 + i, envelope = Math.Sin(Math.PI * i / 48);
                    double y = 37 + envelope * (4 + (Listening ? 6 + energy * 7 : 2)) *
                        Math.Sin(i / 10d - elapsed * (Listening ? 2.5 : 1) + line * 1.7);
                    var point = new Point(x, y);
                    if (i == 0) path.BeginFigure(point, false, false); else path.LineTo(point, true, false);
                }
            }
            curve.Freeze(); dc.DrawGeometry(null, AiGlow, curve); dc.DrawGeometry(null, AiWave, curve);
        }
        double angle = elapsed * .7;
        dc.DrawEllipse(Pearl, null, new Point(37 + 29 * Math.Cos(angle), 37 + 29 * Math.Sin(angle)), 1.7, 1.7);
    }

    private void DrawDial(DrawingContext dc, Palette palette)
    {
        dc.DrawDrawing(palette.Face);
        dc.DrawGeometry(null, Phase == "offline" ? palette.MutedArc : palette.Arc, UpperArc);

        for (int i = 0; i < RestHeights.Length; i++)
        {
            double height = RestHeights[i];
            var brush = i == 3 ? palette.Copper : palette.Ink;
            if (Listening)
            {
                double voice = clock.IsEnabled ? energy : NormalizedLevel;
                double wave = .5 + .5 * Math.Sin(elapsed * 6.4 + i * 1.35);
                height = 5 + (height + 7) * (.32 + voice * .77) * (.55 + wave * .62);
                if (i is >= 2 and <= 4) brush = palette.Copper;
            }
            else if (Phase == "process")
            {
                height = 5 + 8 * (.5 + .5 * Math.Cos(elapsed * 3.1 - i * .84));
            }
            else if (Phase == "offline")
            {
                height *= .68;
                brush = palette.Muted;
            }
            double x = Center.X + (i - 3) * 5.4;
            dc.DrawRoundedRectangle(brush, null, new Rect(x - 1.7, Center.Y - height / 2, 3.4, height), 1.7, 1.7);
        }
    }

    private void DrawTach(DrawingContext dc)
    {
        dc.DrawDrawing(TachFace);
        double voice = clock.IsEnabled ? energy : NormalizedLevel;
        int active = Phase switch
        {
            "listen" => Math.Clamp((int)Math.Round(2 + voice * 4 + Math.Sin(elapsed * 7) * .6), 1, 6),
            "process" => 2 + (int)(elapsed * 4 % 5),
            "offline" => 0,
            "alert" or "reply" => 6,
            _ => 3
        };
        for (int i = 0; i < 6; i++)
        {
            double x = 15 + i * 6.5, height = 5 + i * 2.95;
            dc.DrawLine(i < active ? TachOn : TachOff, new Point(x, 44), new Point(x + .22 * height, 44 - height));
        }
    }

    private static DrawingGroup CreateTachFace()
    {
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            var tile = Geometry.Parse("M 8,17 Q 8,15 10,15 L 58,15 67,24 67,57 Q 67,59 65,59 L 17,59 8,50 Z");
            dc.DrawGeometry(new LinearGradientBrush(ColorOf("#343E36"), ColorOf("#171D1A"), 70),
                Stroke(Solid("#647165"), 1), tile);
            dc.DrawLine(Stroke(Solid("#708074"), 1), new Point(14, 50), new Point(59, 50));
            dc.DrawLine(Stroke(Solid("#BCD680"), 1.6), new Point(14, 20), new Point(23, 20));
        }
        drawing.Freeze();
        return drawing;
    }

    private void DrawGlass(DrawingContext dc)
    {
        dc.DrawDrawing(GlassFace);
        bool animated = Listening || Phase == "process";
        double voice = Listening ? (clock.IsEnabled ? energy : NormalizedLevel) : .35;
        var travel = animated ? elapsed * (Listening ? .52 : .27) : .18;
        for (int ring = 0; ring < 3; ring++)
        {
            double progress = (travel + ring / 3d) % 1;
            double radius = 7 + 19 * progress;
            double fade = Math.Sin(Math.PI * progress);
            dc.PushOpacity((Phase == "offline" ? .25 : .42 + .4 * voice) * fade);
            dc.DrawEllipse(null, Ripple, Center, radius, radius);
            dc.Pop();
        }
        double pulse = Listening ? 1.8 * voice * (.5 + .5 * Math.Sin(elapsed * 5)) : 0;
        dc.DrawEllipse(Pearl, null, Center, 3.6 + pulse, 3.6 + pulse);
    }

    private static DrawingGroup CreateGlassFace()
    {
        var drawing = new DrawingGroup();
        var body = new RadialGradientBrush { GradientOrigin = new Point(.26, .15), RadiusX = .92, RadiusY = .95 };
        body.GradientStops.Add(new GradientStop(ColorOf("#A2CFDA"), 0));
        body.GradientStops.Add(new GradientStop(ColorOf("#4C849C"), .38));
        body.GradientStops.Add(new GradientStop(ColorOf("#344764"), .7));
        body.GradientStops.Add(new GradientStop(ColorOf("#8296B8"), 1));
        using (var dc = drawing.Open())
        {
            dc.DrawEllipse(body, Stroke(Solid("#B8D7E6"), 1), Center, 29.5, 29.5);
            dc.DrawEllipse(null, Stroke(Solid("#459DC8D6"), .8), Center, 26.8, 26.8);
            dc.DrawGeometry(null, Stroke(Solid("#CCF3FCFF"), 1.2),
                Geometry.Parse("M 16,20 A 27,27 0 0 1 33,10.5"));
        }
        drawing.Freeze();
        return drawing;
    }

    private sealed class Palette
    {
        public DrawingGroup Face { get; }
        public SolidColorBrush Ink { get; }
        public SolidColorBrush Copper { get; }
        public SolidColorBrush Muted { get; }
        public Pen Arc { get; }
        public Pen MutedArc { get; }

        public Palette(bool light)
        {
            Ink = Solid(light ? "#34403E" : "#E7ECE8");
            Copper = Solid(light ? "#A6533C" : "#E7A081");
            Muted = Solid(light ? "#84908B" : "#939F99");
            Arc = Stroke(Copper, 1.8);
            MutedArc = Stroke(Muted, 1.3);
            var enamel = new LinearGradientBrush { StartPoint = new Point(.18, 0), EndPoint = new Point(.8, 1) };
            enamel.GradientStops.Add(new GradientStop(ColorOf(light ? "#FDFCF9" : "#394342"), 0));
            enamel.GradientStops.Add(new GradientStop(ColorOf(light ? "#F2F3EF" : "#2A3232"), .6));
            enamel.GradientStops.Add(new GradientStop(ColorOf(light ? "#E5E9E5" : "#202728"), 1));
            var shadow = new RadialGradientBrush();
            shadow.GradientStops.Add(new GradientStop(ColorOf("#42202724"), .76));
            shadow.GradientStops.Add(new GradientStop(ColorOf("#00202724"), 1));
            Face = new DrawingGroup();
            using (var dc = Face.Open())
            {
                dc.DrawEllipse(shadow, null, new Point(37, 39), 35.6, 35.0);
                dc.DrawEllipse(enamel, Stroke(Solid(light ? "#C6CDC8" : "#47504F"), .85), Center, 31.6, 31.6);
                dc.DrawEllipse(null, Stroke(Solid(light ? "#DFE3DD" : "#444D4B"), .8), Center, 27, 27);
            }
            Face.Freeze();
        }

    }

    private static Color ColorOf(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static SolidColorBrush Solid(string hex)
    {
        var brush = new SolidColorBrush(ColorOf(hex));
        brush.Freeze();
        return brush;
    }
    private static Pen Stroke(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }
}
