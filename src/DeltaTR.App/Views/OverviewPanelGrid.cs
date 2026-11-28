using System.Windows;
using System.Windows.Controls;

namespace DeltaTR.App.Views;

/// <summary>Arrange visible instruments in reading order. A lone instrument fills its row.</summary>
public sealed class OverviewPanelGrid : Panel
{
    private const double Gap = 20;
    private const double TwoColumnWidth = 760;

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : TwoColumnWidth;
        return new Size(width, LayoutRows(width, measure: true));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        LayoutRows(finalSize.Width, measure: false);
        return finalSize;
    }

    private double LayoutRows(double width, bool measure)
    {
        int columns = width >= TwoColumnWidth ? 2 : 1;
        var visible = InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed);
        double top = 0;
        foreach (var row in visible.Chunk(columns))
        {
            double cellWidth = row.Length == 1 ? width : (width - Gap) / 2;
            if (measure)
                foreach (var child in row) child.Measure(new Size(cellWidth, double.PositiveInfinity));

            double rowHeight = row.Max(child => child.DesiredSize.Height);
            if (!measure)
                for (int column = 0; column < row.Length; column++)
                    row[column].Arrange(new Rect(column * (cellWidth + Gap), top, cellWidth, rowHeight));
            top += rowHeight + Gap;
        }
        return Math.Max(0, top - Gap);
    }
}
