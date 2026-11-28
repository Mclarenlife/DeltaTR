using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeltaTR.App.Views;

/// <summary>Draws a diffuse shadow outside the panel. Its children stay on WPF's normal vector/text rendering path.</summary>
public sealed class SurfaceBorder : Border
{
    private const int Reach = 22;
    private const int Density = 3;
    private static readonly Dictionary<int, BitmapSource?[,]> Shadows = [];

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width > 0 && height > 0)
        {
            // Surfaces use a uniform radius. Keep the corner slices within very small panels.
            int radius = (int)Math.Floor(Math.Min(CornerRadius.TopLeft, Math.Min(width, height) / 2));
            if (!Shadows.TryGetValue(radius, out var slices))
                Shadows[radius] = slices = MakeShadow(radius);

            Span<double> x = [-Reach, radius, width - radius, width + Reach];
            Span<double> y = [-Reach, radius, height - radius, height + Reach];
            for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
            {
                if (slices[row, col] is { } tile && x[col + 1] > x[col] && y[row + 1] > y[row])
                    dc.DrawImage(tile, new Rect(x[col], y[row], x[col + 1] - x[col], y[row + 1] - y[row]));
            }
        }
        base.OnRender(dc);
    }

    // Nine-slice a static 3x alpha mask. Edges stretch along their length only, so the penumbra
    // keeps the same width at every panel size. Its hollow centre preserves translucent fills.
    private static BitmapSource?[,] MakeShadow(int radius)
    {
        int cap = (Reach + radius) * Density;
        int size = 2 * cap + Density;
        byte[] pixels = new byte[size * size * 4];
        double center = size / (2.0 * Density);

        double EdgeDistance(double dx, double dy)
        {
            double qx = Math.Abs(dx) - .5, qy = Math.Abs(dy) - .5;
            return Math.Min(Math.Max(qx, qy), 0) + Math.Sqrt(Math.Pow(Math.Max(qx, 0), 2) + Math.Pow(Math.Max(qy, 0), 2)) - radius;
        }

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double dx = (x + .5) / Density - center, dy = (y + .5) / Density - center;
            double edge = EdgeDistance(dx, dy);
            double outside = Math.Clamp(edge * Density + .5, 0, 1);
            if (outside == 0) continue;
            double cast = EdgeDistance(dx, dy - 3.5);
            byte alpha = (byte)Math.Round(outside * (33 / (1 + Math.Exp(cast / 4.7)) + 4 / (1 + Math.Exp(edge))));
            int i = (y * size + x) * 4;
            pixels[i] = (byte)(alpha * 33 / 255);
            pixels[i + 1] = (byte)(alpha * 20 / 255);
            pixels[i + 2] = (byte)(alpha * 11 / 255);
            pixels[i + 3] = alpha;
        }

        var mask = BitmapSource.Create(size, size, 96 * Density, 96 * Density, PixelFormats.Pbgra32, null, pixels, size * 4);
        mask.Freeze();
        int[] edges = [0, cap, cap + Density, size];
        var slices = new BitmapSource?[3, 3];
        for (int row = 0; row < 3; row++)
        for (int col = 0; col < 3; col++)
        {
            if (row == 1 && col == 1) continue;
            var cropped = new CroppedBitmap(mask, new Int32Rect(edges[col], edges[row],
                edges[col + 1] - edges[col], edges[row + 1] - edges[row]));
            cropped.Freeze();
            slices[row, col] = cropped;
        }
        return slices;
    }
}
