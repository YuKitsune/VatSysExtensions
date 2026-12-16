using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VatSysExtensions.Controls;

/// <summary>
/// The brushes and the sizes for the beveled (3D) edges of the vatSys controls.
/// </summary>
/// <remarks>
/// vatSys draws its bevels with <c>ControlPaint.DrawBorder3D</c>, which uses the Windows system colours.
/// The colours here are the default Windows values of these system colours.
/// </remarks>
public static class Bevel
{
    /// <summary>
    /// The brush for the edges that face the light (the top and left edges of a raised control).
    /// This is the default Windows "ControlLight" colour.
    /// </summary>
    public static Brush LightBrush = CreateBrush(Color.FromRgb(227, 227, 227));

    /// <summary>
    /// The brush for the edges that face away from the light (the bottom and right edges of a raised control).
    /// This is the default Windows "ControlDarkDark" colour.
    /// </summary>
    public static Brush DarkBrush = CreateBrush(Color.FromRgb(105, 105, 105));

    /// <summary>
    /// The width of the bevel on the edges of a control.
    /// </summary>
    public static Thickness BorderThickness = new(2);

    /// <summary>
    /// The width of a beveled line.
    /// </summary>
    public static double LineWidth = 2;

    /// <summary>
    /// Identifies the <c>Bevel.Orientation</c> attached property.
    /// </summary>
    public static readonly DependencyProperty OrientationProperty =
        DependencyProperty.RegisterAttached(
            "Orientation",
            typeof(Orientation?),
            typeof(Bevel),
            new FrameworkPropertyMetadata(null));

    /// <summary>
    /// Gets the orientation of a beveled <see cref="Separator"/>. If the value is <c>null</c>, the orientation comes
    /// from the nearest <see cref="StackPanel"/>.
    /// </summary>
    public static Orientation? GetOrientation(DependencyObject element)
    {
        return (Orientation?)element.GetValue(OrientationProperty);
    }

    /// <summary>
    /// Sets the orientation of a beveled <see cref="Separator"/>. Use this property if the separator is not in a
    /// <see cref="StackPanel"/>.
    /// </summary>
    public static void SetOrientation(DependencyObject element, Orientation? value)
    {
        element.SetValue(OrientationProperty, value);
    }

    /// <summary>
    /// Identifies the <c>Bevel.BorderType</c> attached property.
    /// </summary>
    /// <remarks>
    /// Set this property on a <see cref="Border"/> to give it beveled edges. The property sets the
    /// <see cref="Border.BorderBrush"/>, and it makes the brush again when the size of the border changes. The bevel
    /// uses the <see cref="Border.BorderThickness"/>. If the value is <c>null</c>, the border has its usual
    /// <see cref="Border.BorderBrush"/>. Usually, you do not set this property directly. Use the RaisedBorderStyle,
    /// the SunkenBorderStyle, the OutlineBorderStyle, or the FrameBorderStyle style.
    /// </remarks>
    public static readonly DependencyProperty BorderTypeProperty =
        DependencyProperty.RegisterAttached(
            "BorderType",
            typeof(BevelType?),
            typeof(Bevel),
            new FrameworkPropertyMetadata(null, OnBorderTypeChanged));

    /// <summary>
    /// Gets how the edges of a <see cref="Border"/> look.
    /// </summary>
    public static BevelType? GetBorderType(DependencyObject element)
    {
        return (BevelType?)element.GetValue(BorderTypeProperty);
    }

    /// <summary>
    /// Sets how the edges of a <see cref="Border"/> look.
    /// </summary>
    public static void SetBorderType(DependencyObject element, BevelType? value)
    {
        element.SetValue(BorderTypeProperty, value);
    }

    static void OnBorderTypeChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not Border border)
            return;

        border.SizeChanged -= OnBorderSizeChanged;
        if (args.NewValue is not null)
            border.SizeChanged += OnBorderSizeChanged;

        UpdateBorderBrush(border);
    }

    static void OnBorderSizeChanged(object sender, SizeChangedEventArgs args)
    {
        UpdateBorderBrush((Border)sender);
    }

    static void UpdateBorderBrush(Border border)
    {
        var bevelType = GetBorderType(border);
        if (bevelType is null)
        {
            border.ClearValue(Border.BorderBrushProperty);
            return;
        }

        border.BorderBrush = BevelBrush.Create(
            bevelType.Value,
            border.RenderSize,
            border.BorderThickness,
            VisualTreeHelper.GetDpi(border));
    }

    static Brush CreateBrush(Color colour)
    {
        var brush = new SolidColorBrush(colour);
        brush.Freeze();
        return brush;
    }
}
