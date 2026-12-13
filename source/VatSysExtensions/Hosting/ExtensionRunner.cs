using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace VatSysExtensions.Hosting;

/// <summary>
/// Starts and stops one <see cref="IExtension"/> for the vatSys Extension Host. Do not use this class in an extension.
/// </summary>
/// <remarks>
/// <para>
/// Each extension merges its own copy of VatSysExtensions and of <c>Microsoft.Extensions.DependencyInjection</c>. In .NET,
/// the identity of a type includes the assembly that contains it. Thus, the extension host cannot give its own
/// <c>IServiceCollection</c> to the extension. The extension host makes this class from the copy of VatSysExtensions that the
/// extension uses, and gives it only .NET Framework types. This class then prepares the service collection with the types
/// of the extension.
/// </para>
/// <para>
/// The extension host finds this class, its constructor, and its methods by their names. Do not change the full name of
/// this class, the parameters of its constructor, or the names and the parameters of its methods.
/// </para>
/// </remarks>
public sealed class ExtensionRunner
{
    readonly Type _extensionType;
    readonly string _id;
    readonly string _assemblyPath;
    readonly Action<int, string, string, Exception?> _log;

    IExtension? _extension;
    ServiceProvider? _serviceProvider;

    /// <param name="extensionType">The class that implements <see cref="IExtension"/>.</param>
    /// <param name="id">The ID from <see cref="ExtensionAttribute"/>.</param>
    /// <param name="assemblyPath">The full path of the file that the extension host loaded the assembly from.</param>
    /// <param name="log">
    /// Gets the logs of the extension: the <c>LogLevel</c> as an integer, the category, the message, and the exception.
    /// </param>
    public ExtensionRunner(Type extensionType, string id, string assemblyPath, Action<int, string, string, Exception?> log)
    {
        _extensionType = extensionType;
        _id = id;
        _assemblyPath = assemblyPath;
        _log = log;
    }

    /// <summary>
    /// Makes a new instance of the extension and its services, and starts the extension.
    /// </summary>
    /// <exception cref="InvalidOperationException">The extension is already started.</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_extension is not null)
            throw new InvalidOperationException($"The extension {_id} is already started");

        var extension = (IExtension)Activator.CreateInstance(_extensionType);

        var services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(new HostLoggerProvider(_log)))
            .AddErrorWindow(_id)
            .AddSingleton(new ExtensionContext(_id, _assemblyPath));

        extension.ConfigureExtension(services);

        // Keep the extension before the start, so that a stop after a failed start can undo the part that was done
        _extension = extension;
        _serviceProvider = services.BuildServiceProvider();

        await extension.StartAsync(_serviceProvider, cancellationToken);
    }

    /// <summary>
    /// Stops the extension, and disposes its services. If the extension is not started, this method does nothing.
    /// </summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_extension is null || _serviceProvider is null)
            return;

        try
        {
            await _extension.StopAsync(_serviceProvider, cancellationToken);
        }
        finally
        {
            // This also disposes the services that the extension added (for example, the plugin messenger closes its
            // mailbox)
            await _serviceProvider.DisposeAsync();
            _extension = null;
            _serviceProvider = null;
        }
    }
}
