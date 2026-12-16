using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using vatsys;
using vatsys.Plugin;
using VatSysExtensions.Core;

namespace VatSysExtensions.Hosting;

/// <summary>
/// Starts and stops one <see cref="IExtension"/> for the vatSys Extension Host. Do not use this class in an extension.
/// </summary>
/// <remarks>
/// <para>
/// Some extensions merge their own copy of VatSysExtensions.Hosting and of <c>Microsoft.Extensions.DependencyInjection</c>.
/// In .NET, the identity of a type includes the assembly that contains it. So the extension host cannot give its own
/// <c>IServiceCollection</c> to the extension. The extension host makes this class from the copy of
/// <c>VatSysExtensions.Hosting</c> that the extension uses, and gives it only .NET Framework types.
/// This class then prepares the service collection with the types of the extension.
/// </para>
/// <para>
/// The extension host finds this class, its constructor, and its methods by their names. Do not change the full name of
/// this class, the parameters of its constructor, or the names and the parameters of its methods.
/// </para>
/// <para>
/// The extension host passes through the vatSys plugin calls (for example, <c>OnFDRUpdate</c> and <c>GetCustomLabelItem</c>)
/// to the methods on this class. The vatSys types are the same in all the extensions, because vatSys loads them one
/// time. The methods call the callbacks and the providers that the extension added with <see cref="IVatSysEvents"/> and
/// <see cref="ICustomItemRegistry"/>.
/// </para>
/// <para>
/// vatSys calls these methods on its own threads, many times each second. The extension adds the callbacks and the
/// providers on other threads. Thus, each change makes a new array, and the vatSys threads read the arrays without a lock.
/// An exception from a callback or a provider goes to the log of the extension, and not to vatSys.
/// </para>
/// </remarks>
public sealed class ExtensionRunner : IVatSysEvents, ICustomItemRegistry
{
    readonly Type _extensionType;
    readonly string _id;
    readonly string _assemblyPath;
    readonly Action<int, string, string, Exception?> _log;

    readonly object _lock = new();
    Action<FDP2.FDR>[] _fdrUpdateCallbacks = [];
    Action<RDP.RadarTrack>[] _radarTrackUpdateCallbacks = [];
    ILabelItemProvider[] _labelItemProviders = [];
    IStripItemProvider[] _stripItemProviders = [];

    IExtension? _extension;
    ServiceProvider? _serviceProvider;

    /// <param name="extensionType">The class that implements <see cref="IExtension"/>.</param>
    /// <param name="id">The ID from the <c>extension.json</c> file of the extension.</param>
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

        var context = new ExtensionContext(_id, _assemblyPath);
        var services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(new HostLoggerProvider(_log)))
            .AddSingleton(context)
            .AddSingleton<IVatSysEvents>(this)
            .AddSingleton<ICustomItemRegistry>(this);

        extension.ConfigureExtension(services, context);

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

        // Stop the vatSys calls first, so that the extension does not get calls while it stops
        lock (_lock)
        {
            _fdrUpdateCallbacks = [];
            _radarTrackUpdateCallbacks = [];
            _labelItemProviders = [];
            _stripItemProviders = [];
        }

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

    void IVatSysEvents.SubscribeToFdrUpdates(Action<FDP2.FDR> callback)
    {
        lock (_lock)
            _fdrUpdateCallbacks = [.._fdrUpdateCallbacks, callback];
    }

    void IVatSysEvents.SubscribeToRadarTrackUpdates(Action<RDP.RadarTrack> callback)
    {
        lock (_lock)
            _radarTrackUpdateCallbacks = [.._radarTrackUpdateCallbacks, callback];
    }

    void ICustomItemRegistry.Register(ILabelItemProvider provider)
    {
        lock (_lock)
            _labelItemProviders = [.._labelItemProviders, provider];
    }

    void ICustomItemRegistry.Register(IStripItemProvider provider)
    {
        lock (_lock)
            _stripItemProviders = [.._stripItemProviders, provider];
    }

    // vatSys calls these methods on its own threads. If the extension does not run, it has no callbacks or providers,
    // and the methods do nothing.

    public void OnFDRUpdate(FDP2.FDR updated)
    {
        foreach (var callback in Volatile.Read(ref _fdrUpdateCallbacks))
            Call(nameof(IVatSysEvents.SubscribeToFdrUpdates), () => callback(updated));
    }

    public void OnRadarTrackUpdate(RDP.RadarTrack updated)
    {
        foreach (var callback in Volatile.Read(ref _radarTrackUpdateCallbacks))
            Call(nameof(IVatSysEvents.SubscribeToRadarTrackUpdates), () => callback(updated));
    }

    // The first provider that does not return null gives the result

    public CustomLabelItem? GetCustomLabelItem(string itemType, Track track, FDP2.FDR flightDataRecord, RDP.RadarTrack radarTrack) =>
        FirstResult(
            Volatile.Read(ref _labelItemProviders),
            p => p.GetCustomLabelItem(itemType, track, flightDataRecord, radarTrack));

    public CustomColour? SelectASDTrackColour(Track track) =>
        FirstResult(
            Volatile.Read(ref _labelItemProviders),
            p => p.SelectASDTrackColour(track));

    public CustomColour? SelectGroundTrackColour(Track track) =>
        FirstResult(
            Volatile.Read(ref _labelItemProviders),
            p => p.SelectGroundTrackColour(track));

    public CustomStripItem? GetCustomStripItem(string itemType, Track track, FDP2.FDR flightDataRecord, RDP.RadarTrack radarTrack) =>
        FirstResult(
            Volatile.Read(ref _stripItemProviders),
            p => p.GetCustomStripItem(itemType, track, flightDataRecord, radarTrack));

    TResult? FirstResult<TProvider, TResult>(TProvider[] providers, Func<TProvider, TResult?> get)
        where TProvider : class
        where TResult : class
    {
        foreach (var provider in providers)
        {
            var result = Call(provider.GetType().Name, () => get(provider));
            if (result is not null)
                return result;
        }

        return null;
    }

    void Call(string source, Action call)
    {
        try
        {
            call();
        }
        catch (Exception ex)
        {
            _log((int)LogLevel.Error, nameof(ExtensionRunner), $"Error in {source}", ex);
        }
    }

    T? Call<T>(string source, Func<T?> call) where T : class
    {
        try
        {
            return call();
        }
        catch (Exception ex)
        {
            _log((int)LogLevel.Error, nameof(ExtensionRunner), $"Error in {source}", ex);
            return null;
        }
    }
}
