using vatsys;

namespace VatSysExtensions.Core;

/// <summary>
/// Subscribes to the updates that vatSys gives only to plugins (<c>IPlugin.OnFDRUpdate</c> and
/// <c>IPlugin.OnRadarTrackUpdate</c>). The vatSys Extension Host, or <c>ExtensionToPluginAdapter</c> in a plugin build,
/// gives the updates to the callbacks.
/// </summary>
/// <remarks>
/// Subscribe in <c>StartAsync</c>. A callback stays subscribed until the extension stops. When the extension starts to
/// stop, the extension host removes all the callbacks before it calls <c>StopAsync</c>. vatSys calls the callbacks on
/// its own threads, not on the UI thread, and can call a callback as soon as it is subscribed.
/// </remarks>
public interface IVatSysEvents
{
    /// <summary>
    /// Calls <paramref name="callback"/> when a flight data record changes.
    /// </summary>
    void SubscribeToFdrUpdates(Action<FDP2.FDR> callback);

    /// <summary>
    /// Calls <paramref name="callback"/> when a radar track changes.
    /// </summary>
    void SubscribeToRadarTrackUpdates(Action<RDP.RadarTrack> callback);
}
