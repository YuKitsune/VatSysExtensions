namespace VatSysExtensions.Core;

/// <summary>
/// Registers the label item and strip item providers. The vatSys Extension Host, or <c>ExtensionToPluginAdapter</c> in a
/// plugin build, asks the providers for the items.
/// </summary>
/// <remarks>
/// Register the providers in <c>StartAsync</c>. A provider stays registered until the extension stops. When the
/// extension starts to stop, the extension host removes all the providers before it calls <c>StopAsync</c>.
/// </remarks>
public interface ICustomItemRegistry
{
    /// <summary>
    /// Registers a label item provider.
    /// </summary>
    void Register(ILabelItemProvider provider);

    /// <summary>
    /// Registers a strip item provider.
    /// </summary>
    void Register(IStripItemProvider provider);
}
