using System.Windows;
using System.Windows.Media;

namespace VatSysExtensions.Controls;

/// <summary>
/// Makes the brush for the edges of a beveled <see cref="System.Windows.Controls.Border"/>.
/// </summary>
/// <seealso cref="Bevel.BorderTypeProperty"/>
static class BevelBrush
{
    /// <summary>
    /// Makes a brush that has the bevel for a border of the given size and thickness. The brush is frozen.
    /// </summary>
    public static Brush Create(BevelType bevelType, Size size, Thickness borderThickness, DpiScale dpi)
    {
        // Draw in the pixels of the screen, and not in WPF units, so that each pixel of the corners is on a pixel of
        // the screen
        var bounds = new Int32Rect(
            0,
            0,
            (int)Math.Round(size.Width * dpi.DpiScaleX),
            (int)Math.Round(size.Height * dpi.DpiScaleY));
        var thickness = new Thickness(
            Math.Round(borderThickness.Left * dpi.DpiScaleX),
            Math.Round(borderThickness.Top * dpi.DpiScaleY),
            Math.Round(borderThickness.Right * dpi.DpiScaleX),
            Math.Round(borderThickness.Bottom * dpi.DpiScaleY));

        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            switch (bevelType)
            {
                case BevelType.Raised:
                    DrawBevel(dc, dpi, bounds, thickness, Bevel.LightBrush, Bevel.DarkBrush, topLeftGetsCorners: true);
                    break;

                case BevelType.Sunken:
                    DrawBevel(dc, dpi, bounds, thickness, Bevel.DarkBrush, Bevel.LightBrush, topLeftGetsCorners: true);
                    break;

                case BevelType.Outline:
                case BevelType.Frame:
                    // Each half of the border is a bevel
                    var outerThickness = new Thickness(
                        Math.Floor(thickness.Left / 2),
                        Math.Floor(thickness.Top / 2),
                        Math.Floor(thickness.Right / 2),
                        Math.Floor(thickness.Bottom / 2));
                    var innerThickness = new Thickness(
                        thickness.Left - outerThickness.Left,
                        thickness.Top - outerThickness.Top,
                        thickness.Right - outerThickness.Right,
                        thickness.Bottom - outerThickness.Bottom);
                    var innerBounds = new Int32Rect(
                        bounds.X + (int)outerThickness.Left,
                        bounds.Y + (int)outerThickness.Top,
                        bounds.Width - (int)outerThickness.Left - (int)outerThickness.Right,
                        bounds.Height - (int)outerThickness.Top - (int)outerThickness.Bottom);

                    if (bevelType == BevelType.Outline)
                    {
                        // The outer half is sunken, and the inner half is raised. In vatSys, the bottom edge and the
                        // right edge of an outline get the shared corners.
                        DrawBevel(dc, dpi, bounds, outerThickness, Bevel.DarkBrush, Bevel.LightBrush, topLeftGetsCorners: false);
                        DrawBevel(dc, dpi, innerBounds, innerThickness, Bevel.LightBrush, Bevel.DarkBrush, topLeftGetsCorners: false);
                    }
                    else
                    {
                        // The outer half is raised, and the inner half is sunken. Each half is drawn as a raised or a
                        // sunken border.
                        DrawBevel(dc, dpi, bounds, outerThickness, Bevel.LightBrush, Bevel.DarkBrush, topLeftGetsCorners: true);
                        DrawBevel(dc, dpi, innerBounds, innerThickness, Bevel.DarkBrush, Bevel.LightBrush, topLeftGetsCorners: true);
                    }

                    break;

                default:
                    throw new NotSupportedException();
            }
        }

        // The brush is in the coordinates of the border, and it does not stretch. Thus, each pixel of the drawing is
        // on the same pixel of the border.
        var area = new Rect(size);
        var brush = new DrawingBrush(drawing)
        {
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = area,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = area
        };

        brush.Freeze();
        return brush;
    }

    // Draws the bevel inside the bounds. The bounds and the thickness are in pixels.
    // The top-right corner and the bottom-left corner are shared by two edges. A diagonal line from the outer corner
    // to the inner corner divides them. If topLeftGetsCorners is true, the top edge and the left edge get the pixels on
    // the line. If not, the bottom edge and the right edge get them.
    static void DrawBevel(
        DrawingContext dc,
        DpiScale dpi,
        Int32Rect bounds,
        Thickness thickness,
        Brush topLeftBrush,
        Brush bottomRightBrush,
        bool topLeftGetsCorners)
    {
        var left = (int)thickness.Left;
        var top = (int)thickness.Top;
        var right = (int)thickness.Right;
        var bottom = (int)thickness.Bottom;
        var rightEdgeX = bounds.X + bounds.Width - right;
        var bottomEdgeY = bounds.Y + bounds.Height - bottom;

        // Top edge and left edge, without the shared corners
        FillPixels(dc, dpi, topLeftBrush, bounds.X, bounds.Y, bounds.Width - right, top);
        FillPixels(dc, dpi, topLeftBrush, bounds.X, bounds.Y + top, left, bounds.Height - top - bottom);

        // Right edge and bottom edge, without the shared corners
        FillPixels(dc, dpi, bottomRightBrush, rightEdgeX, bounds.Y + top, right, bounds.Height - top);
        FillPixels(dc, dpi, bottomRightBrush, bounds.X + left, bottomEdgeY, bounds.Width - left - right, bottom);

        // Top-right corner
        for (var row = 0; row < top; row++)
        {
            for (var column = 0; column < right; column++)
            {
                var isTopEdge = IsAboveDiagonal((column + 0.5) / right + (row + 0.5) / top, topLeftGetsCorners);
                var brush = isTopEdge ? topLeftBrush : bottomRightBrush;
                FillPixels(dc, dpi, brush, rightEdgeX + column, bounds.Y + row, 1, 1);
            }
        }

        // Bottom-left corner
        for (var row = 0; row < bottom; row++)
        {
            for (var column = 0; column < left; column++)
            {
                var isLeftEdge = IsAboveDiagonal((column + 0.5) / left + (row + 0.5) / bottom, topLeftGetsCorners);
                var brush = isLeftEdge ? topLeftBrush : bottomRightBrush;
                FillPixels(dc, dpi, brush, bounds.X + column, bottomEdgeY + row, 1, 1);
            }
        }
    }

    // The diagonal is at 1. Above the diagonal is less than 1.
    static bool IsAboveDiagonal(double position, bool includeDiagonal)
    {
        return includeDiagonal ? position <= 1 : position < 1;
    }

    // Fills a rectangle of pixels
    static void FillPixels(DrawingContext dc, DpiScale dpi, Brush brush, int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0)
            return;

        var rect = new Rect(
            x / dpi.DpiScaleX,
            y / dpi.DpiScaleY,
            width / dpi.DpiScaleX,
            height / dpi.DpiScaleY);

        dc.DrawRectangle(brush, null, rect);
    }
}
