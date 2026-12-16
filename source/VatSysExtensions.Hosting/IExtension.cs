using Microsoft.Extensions.DependencyInjection;

namespace VatSysExtensions.Hosting;

/// <summary>
/// An extension that the vatSys Extension Host starts and stops while vatSys runs. The entry assembly in the
/// <c>extension.json</c> file of the extension must have exactly one class that implements this interface. The class must
/// have a public constructor that has no parameters.
/// </summary>
/// <remarks>
/// <para>
/// Each start uses a new instance of the class and a new service collection. The extension host calls the methods in this
/// sequence: <see cref="ConfigureExtension"/>, <see cref="StartAsync"/>, and then <see cref="StopAsync"/>. After the
/// stop, the extension host disposes the service provider.
/// </para>
/// <para>
/// The old assembly stays in memory until vatSys closes. Thus, <see cref="StopAsync"/> must undo all that
/// <see cref="StartAsync"/> did: close the windows, remove the menu items, remove the Harmony patches, and unsubscribe
/// from the static events. If it does not, the old build continues to run at the same time as the new build.
/// </para>
/// <para>
/// The extension host calls the methods on the vatSys UI thread. The continuations after <c>await</c> also run on the UI
/// thread, unless you use <c>ConfigureAwait(false)</c>.
/// </para>
/// </remarks>
public interface IExtension
{
    /// <summary>
    /// Adds the services of the extension. The service collection already contains the logging services (the logs show
    /// in the Extension Manager) and <see cref="ExtensionContext"/>.
    /// </summary>
    /// <param name="services">The service collection to add the services to.</param>
    /// <param name="context">
    /// Information about the extension. Use it when a service needs it before the service provider is available (for
    /// example, to find a configuration file beside the assembly).
    /// </param>
    void ConfigureExtension(IServiceCollection services, ExtensionContext context);

    /// <summary>
    /// Starts the extension.
    /// </summary>
    /// <param name="serviceProvider">The services from <see cref="ConfigureExtension"/>.</param>
    /// <param name="cancellationToken">Cancelled when the start takes too long.</param>
    Task StartAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken);

    /// <summary>
    /// Stops the extension, and undoes all that <see cref="StartAsync"/> did.
    /// </summary>
    /// <param name="serviceProvider">The services from <see cref="ConfigureExtension"/>.</param>
    /// <param name="cancellationToken">Cancelled when the extension takes too long to stop.</param>
    Task StopAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken);
}
