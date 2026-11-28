using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeltaTR.App.Views;

namespace DeltaTR.App.Diagnostics;

internal static class SurfaceRenderingSmoke
{
    // Render an isolated panel at three device scales to catch hard clips and missing shadows.
    internal static void Check(double scale)
    {
        var canvas = new Canvas { Background = Brushes.White };
        var panel = new SurfaceBorder
        {
            Width = 160, Height = 96, CornerRadius = (CornerRadius)Application.Current.FindResource("PanelRadius"),
            Background = new SolidColorBrush(Color.FromRgb(96, 96, 96))
        };
        Canvas.SetLeft(panel, 32);
        Canvas.SetTop(panel, 32);
        canvas.Children.Add(panel);
        canvas.Measure(new Size(224, 160));
        canvas.Arrange(new Rect(0, 0, 224, 160));
        canvas.UpdateLayout();

        var bitmap = new RenderTargetBitmap((int)(224 * scale), (int)(160 * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(canvas);
        int stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        int Red(int x, int y) => pixels[y * stride + x * 4 + 2];
        int At(double x, double y) => Red((int)(x * scale), (int)(y * scale));
        int edge = (int)(32 * scale), span = (int)Math.Ceiling(panel.CornerRadius.TopLeft * scale);
        int blended = 0;
        for (int y = edge; y < edge + span; y++)
            for (int x = edge; x < edge + span; x++)
                if (Red(x, y) is > 98 and < 225) blended++;

        if (blended < 5 || At(112, 110) != 96 || At(112, 130) >= At(112, 142) || At(112, 155) != 255)
            throw new InvalidOperationException($"Rounded panel edge or shadow failed at {scale:P0}.");
    }
}
