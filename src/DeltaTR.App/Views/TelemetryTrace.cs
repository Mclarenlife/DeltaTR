using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DeltaTR.App.ViewModels;

namespace DeltaTR.App.Views;

/// <summary>One minute of timestamped samples. Gaps stay visible when the simulator stops reporting.</summary>
public sealed class TelemetryTrace : FrameworkElement
{
    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(nameof(Samples),
        typeof(IReadOnlyList<TraceSample>), typeof(TelemetryTrace), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public IReadOnlyList<TraceSample>? Samples { get => (IReadOnlyList<TraceSample>?)GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
    public static readonly DependencyProperty ThermalProperty = DependencyProperty.Register(nameof(Thermal),
        typeof(bool), typeof(TelemetryTrace), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool Thermal { get => (bool)GetValue(ThermalProperty); set => SetValue(ThermalProperty, value); }
    public static readonly DependencyProperty LabelBrushProperty = DependencyProperty.Register(nameof(LabelBrush),
        typeof(Brush), typeof(TelemetryTrace), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush LabelBrush { get => (Brush)GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth - 43, height = ActualHeight - 29;
        if (width < 50 || height < 25) return;
        var rows = Samples ?? [];
        int count = Thermal ? 4 : 1;
        double? Value(TraceSample row, int index) => Thermal ? row.Tyres[index] : row.Speed;
        var values = rows.SelectMany(row => Enumerable.Range(0, count).Select(i => Value(row, i))).OfType<double>().ToArray();
        double floor = values.Length > 0 && Thermal ? Math.Floor((values.Min() - 1) / 5) * 5 : 0;
        double ceil = values.Length == 0 ? 1 : Math.Max(floor + 5, Math.Ceiling((values.Max() + 1) / 5) * 5);
        var grid = new Pen((Brush)FindResource("Rule"), 0.75);
        void Label(string label, double x, double y)
        {
            var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI, Microsoft YaHei UI"), 11, LabelBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point(x, y));
        }
        for (int i = 0; i <= 2; i++)
        {
            double y = 8 + height * i / 2;
            dc.DrawLine(grid, new Point(37, y), new Point(37 + width, y));
            if (values.Length > 0) Label((ceil - (ceil - floor) * i / 2).ToString("0.#"), 0, y - 7);
        }
        double seconds = rows.Count > 1 ? Math.Clamp(Math.Ceiling((rows[^1].At - rows[0].At).TotalSeconds), 2, 60) : 60;
        Label($"−{seconds:0} s", 37, height + 12);
        Label($"−{seconds / 2:0.#} s", 28 + width / 2, height + 12);
        Label("现在", width + 14, height + 12);
        if (values.Length == 0) { Label("等待有效采样", 45, height / 2 - 13); return; }
        for (int channel = 0; channel < count; channel++)
        {
            var color = (SolidColorBrush)FindResource("Trace" + channel);
            var pen = new Pen(color, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var wash = new LinearGradientBrush(Color.FromArgb(36, color.Color.R, color.Color.G, color.Color.B),
                Color.FromArgb(0, color.Color.R, color.Color.G, color.Color.B), 90)
                { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 8), EndPoint = new Point(0, height + 8) };
            Point? last = null;
            DateTimeOffset prior = default;
            foreach (var row in rows)
            {
                var v = Value(row, channel);
                if (v is null) { last = null; continue; }
                var point = new Point(37 + width * (1 - (rows[^1].At - row.At).TotalSeconds / seconds),
                    8 + height * (ceil - v.Value) / (ceil - floor));
                if (last is { } from && (row.At - prior).TotalSeconds <= 2.5)
                {
                    if (!Thermal)
                    {
                        var underLine = new StreamGeometry();
                        using (var fill = underLine.Open())
                        {
                            fill.BeginFigure(from, true, true);
                            fill.LineTo(point, false, false);
                            fill.LineTo(new Point(point.X, height + 8), false, false);
                            fill.LineTo(new Point(from.X, height + 8), false, false);
                        }
                        dc.DrawGeometry(wash, null, underLine);
                    }
                    dc.DrawLine(pen, from, point);
                }
                else dc.DrawEllipse(color, null, point, 1.5, 1.5);
                last = point;
                prior = row.At;
            }
            if (last is { } tip) dc.DrawEllipse(color, null, tip, 3, 3);
        }
    }
}
