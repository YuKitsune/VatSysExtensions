namespace VatSysExtensions.Controls;

/// <summary>
/// How the edges of a beveled <see cref="System.Windows.Controls.Border"/> look.
/// </summary>
public enum BevelType
{
    /// <summary>
    /// The content looks higher than the surrounding area.
    /// </summary>
    Raised,

    /// <summary>
    /// The content looks lower than the surrounding area.
    /// </summary>
    Sunken,

    /// <summary>
    /// A groove around the content: a sunken edge outside a raised edge.
    /// Each edge is half of <see cref="System.Windows.Controls.Border.BorderThickness"/>.
    /// </summary>
    Outline,

    /// <summary>
    /// A frame around the content: a raised edge outside a sunken edge, as vatSys draws a box around a value.
    /// Each edge is half of <see cref="System.Windows.Controls.Border.BorderThickness"/>.
    /// </summary>
    Frame
}