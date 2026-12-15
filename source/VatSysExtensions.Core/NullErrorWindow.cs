namespace VatSysExtensions.Core;

/// <summary>
/// Shows no errors. The VatSysExtensions services use it when no <see cref="IErrorWindow"/> is registered.
/// </summary>
public sealed class NullErrorWindow : IErrorWindow
{
    /// <summary>
    /// The one instance of the class.
    /// </summary>
    public static readonly NullErrorWindow Instance = new();

    NullErrorWindow()
    {
    }

    /// <inheritdoc/>
    public void Show(string message)
    {
    }
}
