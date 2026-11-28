using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeltaTR.App.Themes;

/// <summary>Resolution-independent artwork is drawn once for each colour scheme.</summary>
internal sealed class SceneMaterials
{
    private readonly DrawingBrush light = Pattern(true);
    private readonly DrawingBrush dark = Pattern(false);
    private readonly Lazy<DrawingBrush> photograph = new(Photograph);

    public void Apply(ResourceDictionary resources, bool lightMode, bool photo)
    {
        bool whiteInk = photo || !lightMode;
        var pattern = lightMode ? light : dark;
        resources["PatternPreviewBrush"] = pattern;
        resources["SceneBrush"] = photo ? photograph.Value : pattern;
        resources["SceneInk"] = Ink(whiteInk ? "#FAFAF5" : "#252923");
        resources["SceneMuted"] = Ink(whiteInk ? "#DCE1DA" : "#48544F");
        resources["SceneTile"] = Ink(whiteInk ? "#B1272C2B" : "#CCFFFFFF");
        resources["SceneRule"] = Ink(whiteInk ? "#55E4EBE5" : "#37858D82");
    }

    private static SolidColorBrush Ink(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    private static DrawingBrush Pattern(bool light)
    {
        var background = new LinearGradientBrush(light ? Color.FromRgb(249,248,244) : Color.FromRgb(49,56,56),
            light ? Color.FromRgb(219,225,218) : Color.FromRgb(28,35,37), 28);
        var drawing = new DrawingGroup();
        var bounds = new Rect(0, 0, 1000, 700);
        drawing.ClipGeometry = new RectangleGeometry(bounds);
        using (var dc = drawing.Open())
        {
            dc.DrawRectangle(background, null, bounds);
            var contour = Ink(light ? "#42849185" : "#506F837E");
            var ridge = Ink(light ? "#85FFFFFF" : "#387D8A83");
            for (int i = 0; i < 10; i++)
            {
                // Parallel, banked curves cross the sheet and open up towards the outside.
                double shift = i * (11 + i * 0.7);
                var path = new StreamGeometry();
                using (var p = path.Open())
                {
                    p.BeginFigure(new Point(390 + shift, -40), false, false);
                    p.BezierTo(new Point(425 + shift, 180), new Point(600 + shift, 115), new Point(603 + shift, 316), true, true);
                    p.BezierTo(new Point(625 + shift, 545), new Point(825 + shift, 527), new Point(1020 + shift, 740), true, true);
                }
                dc.DrawGeometry(null, new Pen(i == 4 ? Ink(light ? "#A8B87156" : "#CBBF876B") : contour, i == 4 ? 2.8 : 1.6), path);
                dc.PushTransform(new TranslateTransform(2.5, 0));
                dc.DrawGeometry(null, new Pen(ridge, 1.9), path);
                dc.Pop();
            }
        }
        return Finish(drawing);
    }

    private static DrawingBrush Photograph()
    {
        var scene = new BitmapImage(new Uri("pack://application:,,,/DeltaTR.App;component/Assets/track-atmosphere.jpg"));
        var bounds = new Rect(0, 0, scene.PixelWidth, scene.PixelHeight);
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.DrawImage(scene, bounds);
            var shade = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0.1, 1) };
            shade.GradientStops.Add(new(Color.FromArgb(163, 20, 26, 26), 0));
            shade.GradientStops.Add(new(Color.FromArgb(43, 20, 26, 26), 0.43));
            shade.GradientStops.Add(new(Color.FromArgb(193, 20, 26, 26), 1));
            dc.DrawRectangle(shade, null, bounds);
        }
        var brush = new DrawingBrush(drawing)
        {
            Stretch = Stretch.UniformToFill, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            Viewbox = new Rect(.17, 0, .75, 1), AlignmentX = AlignmentX.Right
        };
        brush.Freeze();
        return brush;
    }

    private static DrawingBrush Finish(DrawingGroup drawing)
    {
        var brush = new DrawingBrush(drawing) { Stretch = Stretch.UniformToFill };
        brush.Freeze();
        return brush;
    }
}
