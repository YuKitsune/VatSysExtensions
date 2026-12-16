using System.Diagnostics;
using Microsoft.Extensions.Logging;
using vatsys;
using vatsys.Plugin;
using VatSysExtensions.Core;

namespace VatSysExtensions.Hosting;

/// <summary>
/// Runs an extension as a normal vatSys plugin, without the vatSys Extension Host. Inherit from this class, so that the
/// same extension can also ship as a plugin.
/// </summary>
/// <remarks>
/// <para>
/// The extension gets the same services as in the extension host. The extension starts when vatSys makes the plugin,
/// while vatSys makes its main form. Thus, the main form is not ready when the extension starts (in the extension host,
/// it is). An extension that changes the main form must wait until the message loop is idle for the first time (for
/// example, with <c>Application.Idle</c>). vatSys cannot unload a plugin, thus the extension stops only when the vatSys
/// process exits.
/// </para>
/// <para>
/// vatSys has no log for the plugins, thus the logs of the extension go to <see cref="Trace"/>. If the start fails, the
/// vatSys error window shows the error.
/// </para>
/// <para>
/// The adapter gives the vatSys plugin calls to the callbacks and the providers that the extension added with
/// <see cref="IVatSysEvents"/> and <see cref="ICustomItemRegistry"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// [Export(typeof(IPlugin))]
/// public class Plugin() : ExtensionToPluginAdapter&lt;Extension&gt;("dev.example.my-extension", "My Extension");
/// </code>
/// </example>
/// <typeparam name="TExtension">The class that implements <see cref="IExtension"/>.</typeparam>
public abstract class ExtensionToPluginAdapter<TExtension> : IPlugin, ILabelPlugin, IStripPlugin
    where TExtension : IExtension, new()
{
    readonly ExtensionRunner _runner;
    readonly string _id;

    /// <param name="id">
    /// The ID of the extension (the ID in its <c>extension.json</c> file). The extension gets it from
    /// <see cref="ExtensionContext"/>.
    /// </param>
    /// <param name="name">The name of the plugin. vatSys shows it in its list of plugins.</param>
    protected ExtensionToPluginAdapter(string id, string name)
    {
        _id = id;
        Name = name;
        _runner = new ExtensionRunner(typeof(TExtension), id, typeof(TExtension).Assembly.Location, Log);

        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        _ = StartAsync();
    }

    public string Name { get; }

    public void OnFDRUpdate(FDP2.FDR updated) => _runner.OnFDRUpdate(updated);

    public void OnRadarTrackUpdate(RDP.RadarTrack updated) => _runner.OnRadarTrackUpdate(updated);

    public CustomLabelItem? GetCustomLabelItem(string itemType, Track track, FDP2.FDR flightDataRecord, RDP.RadarTrack radarTrack) =>
        _runner.GetCustomLabelItem(itemType, track, flightDataRecord, radarTrack);

    public CustomColour? SelectASDTrackColour(Track track) => _runner.SelectASDTrackColour(track);

    public CustomColour? SelectGroundTrackColour(Track track) => _runner.SelectGroundTrackColour(track);

    public CustomStripItem? GetCustomStripItem(string itemType, Track track, FDP2.FDR flightDataRecord, RDP.RadarTrack radarTrack) =>
        _runner.GetCustomStripItem(itemType, track, flightDataRecord, radarTrack);

    // Nothing waits for the start, thus this method must catch all the exceptions
    async Task StartAsync()
    {
        try
        {
            await _runner.StartAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            Errors.Add(new Exception($"Cannot start {Name}: {ex.Message}", ex), Name);

            // Undo the part of the start that was done, as the extension host does
            await StopAsync();
        }
    }

    // The process has little time to exit, so do not wait until the extension is stopped
    void OnProcessExit(object sender, EventArgs e) => _ = StopAsync();

    async Task StopAsync()
    {
        try
        {
            await _runner.StopAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            Log((int)LogLevel.Error, nameof(ExtensionToPluginAdapter<TExtension>), $"Cannot stop {Name}", ex);
        }
    }

    void Log(int level, string category, string message, Exception? exception)
    {
        var text = $"[{(LogLevel)level}] {category}: {message}";
        Trace.WriteLine(exception is null ? text : $"{text}{Environment.NewLine}{exception}", _id);
    }
}
