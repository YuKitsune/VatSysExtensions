using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VatSysExtensions.Controls;

/// <summary>
/// The direction that an <see cref="Arrow"/> points to.
/// </summary>
public enum Direction
{
    Left, Up, Right, Down
};

/// <summary>
/// An arrow control with 3D beveled edges. The arrow fills the control.
/// </summary>
/// <remarks>
/// The arrow is drawn one pixel at a time, with no anti-aliasing. Thus, the points reach the edges of the control.
/// The light comes from the top left. Thus, the side of the arrow that faces up or left is light, and the other side is
/// dark. At 100% scale, the bevel is 2 pixels wide on all the edges. For example, a 10 x 10 up arrow is:
/// <code>
///     LD
///     LD
///    LLDD
///    LLDD
///   LL..DD
///   LL..DD
///  LL....DD
///  LL....DD
/// LLDDDDDDDD
/// LLDDDDDDDD
/// </code>
/// L is light, D is dark, and . is the <see cref="Control.Foreground"/>.
/// </remarks>
public class Arrow : Control
{
    /// <summary>
    /// Identifies the <see cref="Direction"/> dependency property.
    /// </summary>
    public static readonly DependencyProperty DirectionProperty =
        DependencyProperty.Register(
            nameof(Direction),
            typeof(Direction),
            typeof(Arrow),
            new FrameworkPropertyMetadata(
                Direction.Up,
                FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// The direction that the arrow points to. The default is <see cref="Controls.Direction.Up"/>.
    /// </summary>
    public Direction Direction
    {
        get => (Direction) GetValue(DirectionProperty);
        set => SetValue(DirectionProperty, value);
    }

    /// <summary>
    /// Makes an arrow that is 9 by 9 pixels.
    /// </summary>
    public Arrow()
    {
        Width = 9;
        Height = 9;

        // Put the control on full pixels, so that each pixel of the arrow is on a pixel of the screen
        UseLayoutRounding = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        // Draw in the pixels of the screen, and not in WPF units, so that the arrow is correct at all scales
        var dpi = VisualTreeHelper.GetDpi(this);
        var pixelSize = new Size(1 / dpi.DpiScaleX, 1 / dpi.DpiScaleY);
        var width = (int) Math.Round(ActualWidth * dpi.DpiScaleX);
        var height = (int) Math.Round(ActualHeight * dpi.DpiScaleY);

        if (width <= 0 || height <= 0)
            return;

        // The bevel is 2 pixels wide at 100% scale
        var bevel = Math.Max(1, (int) Math.Round(2 * dpi.DpiScaleX));

        var foreground = Foreground ?? Brushes.Black;
        foreach (var pixel in GetPixels(width, height, Direction, bevel))
        {
            var brush = pixel.Shade switch
            {
                Shade.Light => Bevel.LightBrush,
                Shade.Dark => Bevel.DarkBrush,
                _ => foreground
            };

            var rect = new Rect(new Point(pixel.X * pixelSize.Width, pixel.Y * pixelSize.Height), pixelSize);
            dc.DrawRectangle(brush, null, rect);
        }
    }

    enum Shade
    {
        Fill, Light, Dark
    }

    // Gives the pixels of the arrow, and the shade of each pixel.
    //
    // Each row (across the arrow) is centered, and gets wider from the point to the base. The width increases by 2
    // pixels at regular steps. The row at the point is 1 pixel (or 2 pixels if the base has an even number of pixels),
    // and the row at the base fills the control. Thus, the arrow reaches all the edges of the control.
    //
    // Each row goes from the side that faces up or left (the light side) to the other side (the dark side). The first
    // pixels of the row are light, and the last pixels of the row are dark. The rows at the base are the bevel of the
    // base. The base of an up arrow or a left arrow is dark, and the base of a down arrow or a right arrow is light.
    static IEnumerable<(int X, int Y, Shade Shade)> GetPixels(int width, int height, Direction direction, int bevel)
    {
        var isVertical = direction is Direction.Up or Direction.Down;
        var baseLength = isVertical ? width : height;
        var length = isVertical ? height : width;
        var parity = baseLength % 2;
        var baseShade = direction is Direction.Up or Direction.Left ? Shade.Dark : Shade.Light;

        for (var row = 0; row < length; row++)
        {
            // The width of the row, with the same parity as the base, so that the row is centered. Round half values
            // away from zero, so that the width increases at regular steps. The default rounding (to the nearest even
            // number) makes some steps larger than others, and the arrow bulges.
            var halfWidth = Math.Round(((double) baseLength * (row + 1) / length - parity) / 2, MidpointRounding.AwayFromZero);
            var rowWidth = (int) halfWidth * 2 + parity;
            rowWidth = Math.Max(rowWidth, parity == 1 ? 1 : 2);
            rowWidth = Math.Min(rowWidth, baseLength);

            // The number of light pixels and dark pixels at the ends of the row. In a narrow row, the light side and
            // the dark side share the row, and the dark side gets the center pixel.
            var isBase = row >= length - bevel;
            var lightCount = Math.Min(bevel, rowWidth / 2);
            var darkCount = Math.Min(bevel, rowWidth - lightCount);

            var start = (baseLength - rowWidth) / 2;
            for (var across = 0; across < rowWidth; across++)
            {
                Shade shade;
                if (across < lightCount)
                    shade = Shade.Light;
                else if (across >= rowWidth - darkCount)
                    shade = Shade.Dark;
                else if (isBase)
                    shade = baseShade;
                else
                    shade = Shade.Fill;

                var position = start + across;
                var (x, y) = direction switch
                {
                    Direction.Up => (position, row),
                    Direction.Down => (position, height - 1 - row),
                    Direction.Left => (row, position),
                    Direction.Right => (width - 1 - row, position),
                    _ => throw new NotSupportedException()
                };

                yield return (x, y, shade);
            }
        }
    }
}
