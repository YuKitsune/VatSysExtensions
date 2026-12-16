using System.Windows;
using System.Windows.Controls;

namespace VatSysExtensions.Controls;

/// <summary>
/// Shows or hides the value above the thumb of a <see cref="Slider"/>.
/// </summary>
public static class SliderValue
{
    /// <summary>
    /// Identifies the <c>SliderValue.IsVisible</c> attached property.
    /// </summary>
    /// <remarks>
    /// The default value is <c>true</c>. If the value is <c>false</c>, the slider does not show its value, and it does
    /// not keep space for the value above the bar. The value is inherited, thus the thumb of the slider gets it.
    /// </remarks>
    public static readonly DependencyProperty IsVisibleProperty =
        DependencyProperty.RegisterAttached(
            "IsVisible",
            typeof(bool),
            typeof(SliderValue),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>
    /// Gets a value that shows if the slider shows its value above the thumb.
    /// </summary>
    public static bool GetIsVisible(DependencyObject element)
    {
        return (bool)element.GetValue(IsVisibleProperty);
    }

    /// <summary>
    /// Sets a value that shows if the slider shows its value above the thumb.
    /// </summary>
    public static void SetIsVisible(DependencyObject element, bool value)
    {
        element.SetValue(IsVisibleProperty, value);
    }
}
