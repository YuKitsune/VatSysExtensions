using vatsys;

namespace VatSysExtensions.Core;

/// <summary>
/// Subscribes to the updates that vatSys gives only to plugins (<c>IPlugin.OnFDRUpdate</c> and
/// <c>IPlugin.OnRadarTrackUpdate</c>). The vatSys Extension Host, or <c>ExtensionToPluginAdapter</c> in a plugin build,
/// gives the updates to the callbacks.
/// </summary>
/// <remarks>
/// Subscribe in <c>StartAsync</c>, and dispose the subscriptions in <c>StopAsync</c>. When the extension stops, the
/// callbacks that are still subscribed are also removed. vatSys calls the callbacks on its own threads, not
/// on the UI thread.
/// </remarks>
public interface IVatSysEvents
{
    /// <summary>
    /// Calls <paramref name="callback"/> when a flight data record changes.
    /// </summary>
    /// <returns>Removes the callback when you dispose it.</returns>
    void SubscribeToFdrUpdates(Action<FDP2.FDR> callback);

    /// <summary>
    /// Calls <paramref name="callback"/> when a radar track changes.
    /// </summary>
    /// <returns>Removes the callback when you dispose it.</returns>
    void SubscribeToRadarTrackUpdates(Action<RDP.RadarTrack> callback);
}
