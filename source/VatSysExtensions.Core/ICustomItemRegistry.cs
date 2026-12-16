namespace VatSysExtensions.Core;

/// <summary>
/// Registers the label item and strip item providers. The vatSys Extension Host, or <c>ExtensionToPluginAdapter</c> in a
/// plugin build, asks the providers for the items.
/// </summary>
/// <remarks>
/// Register the providers in <c>StartAsync</c>, and dispose the registrations in <c>StopAsync</c>. When the extension
/// stops, the providers that are still registered are also removed.
/// </remarks>
public interface ICustomItemRegistry
{
    /// <summary>
    /// Registers a label item provider.
    /// </summary>
    /// <returns>Removes the provider when you dispose it.</returns>
    void Register(ILabelItemProvider provider);

    /// <summary>
    /// Registers a strip item provider.
    /// </summary>
    /// <returns>Removes the provider when you dispose it.</returns>
    void Register(IStripItemProvider provider);
}
