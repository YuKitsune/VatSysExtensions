using System.Collections.Concurrent;
using HarmonyLib;
using Microsoft.Extensions.Logging;
using vatsys;
using VatSysExtensions.Alerts.Internal;
using Contributor = System.Tuple<
    string,
    System.Func<string, System.Collections.Generic.IEnumerable<object>>,
    System.Func<System.Collections.Generic.IEnumerable<object>>,
    System.Func<int>>;

namespace VatSysExtensions.Alerts.VatSys;

/// <summary>
/// Shows the alerts of one plugin in vatSys.
/// </summary>
/// <remarks>
/// <para>
/// The bridge adds the plugin to the <see cref="AlertContributors"/>, and applies the <see cref="AlertsPatches"/>. The
/// patches of any plugin show the alerts of all the contributors, so the alerts of the plugin are shown while any plugin
/// has its patches on vatSys. Each plugin has its own bridge, and the bridges do not depend on each other: a plugin can
/// stop at any time, and the plugins can have different versions of the library.
/// </para>
/// <para>
/// vatSys draws <c>vatsys.Alert</c> objects. So each alert of the plugin has one: the "shadow" of the alert. Its type
/// selects how vatSys draws it:
/// </para>
/// <list type="bullet">
/// <item>Emergency: <see cref="AlertTypes.EMG"/>. vatSys shows it in the emergency label item with the emergency colour.</item>
/// <item>Warning: <see cref="PluginWarningType"/>. vatSys shows it in the warning label item with the warning colour.</item>
/// </list>
/// <para>
/// The shadow has the text of the alert as its name, and the label shows the name (see the transpiler in
/// <see cref="AlertsPatches"/>). A shadow has no track: vatSys looks for its own alerts by track and type (for example
/// <c>HasAlert(track, AlertTypes.EMG)</c>), and does not find the alerts of the plugins.
/// </para>
/// <para>
/// When the controller inhibits or cancels the alert in the label, vatSys changes the shadow, and the bridge changes the
/// <see cref="AlertStore"/> of the plugin.
/// </para>
/// </remarks>
sealed class AlertsBridge : IDisposable
{
    /// <summary>
    /// The type of the shadow of a plugin warning. It is not a vatSys alert type, so no vatSys code looks for it.
    /// </summary>
    const AlertTypes PluginWarningType = (AlertTypes)(1 << 30);

    const AlertTypes PluginEmergencyType = AlertTypes.EMG;

    readonly AlertStore _store;
    readonly string _owner;
    readonly ILogger _logger;
    readonly VatSysAlertInterop _interop;
    readonly AlertContributors _contributors;
    readonly Contributor _contributor;
    readonly EventHandler _shadowChangedHandler;

    // Each bridge has its own Harmony ID, so that it removes only its own patches
    readonly string _harmonyId = $"{AlertsPatches.HarmonyIdPrefix}{Guid.NewGuid():N}";
    readonly Harmony _harmony;

    // Serializes the changes to the shadows
    readonly object _shadowsLock = new();

    // The shadow of each alert in the store, and the alert of each shadow. vatsys.Alert does not override Equals, so
    // the shadows are compared by reference.
    readonly ConcurrentDictionary<AlertKey, object> _shadows = new();
    readonly ConcurrentDictionary<object, AlertKey> _keys = new();

    bool _disposed;

    AlertsBridge(AlertStore store, string owner, ILogger logger, VatSysAlertInterop interop, AlertContributors contributors)
    {
        _store = store;
        _owner = owner;
        _logger = logger;
        _interop = interop;
        _contributors = contributors;
        _harmony = new Harmony(_harmonyId);
        _shadowChangedHandler = OnShadowChanged;
        _contributor = Tuple.Create<string, Func<string, IEnumerable<object>>, Func<IEnumerable<object>>, Func<int>>(
            owner,
            GetShadows,
            GetAllShadows,
            GetTonePriority);
    }

    /// <summary>
    /// Shows the alerts of the store in vatSys. Dispose the bridge to stop.
    /// </summary>
    /// <exception cref="MissingMemberException">This version of vatSys is not supported.</exception>
    public static AlertsBridge Start(AlertStore store, string owner, ILogger logger) =>
        Start(store, owner, logger, AlertContributors.Default);

    internal static AlertsBridge Start(AlertStore store, string owner, ILogger logger, AlertContributors contributors)
    {
        var bridge = new AlertsBridge(store, owner, logger, VatSysAlertInterop.Shared, contributors);
        store.Changed += bridge.OnStoreChanged;
        foreach (var alert in store.Alerts)
            bridge.SyncShadow(alert.Key);

        if (contributors.Add(bridge._contributor) is not null)
            logger.LogWarning("Another plugin had the alert owner name {Owner}. Its alerts are no longer shown", owner);

        // If the patches fail, the alerts of the plugin are still shown by the patches of other plugins
        try
        {
            AlertsPatches.Apply(bridge._harmony, bridge._interop, logger);
        }
        catch (Exception ex)
        {
            bridge._harmony.UnpatchAll(bridge._harmonyId);
            logger.LogError(ex, "Cannot patch vatSys. The alerts of {Owner} are shown only if another plugin patched vatSys", owner);
        }

        bridge.Refresh();
        return bridge;
    }

    /// <summary>
    /// Removes the alerts of the plugin from vatSys, and removes the patches. The patches of the other plugins stay.
    /// </summary>
    public void Dispose()
    {
        lock (_shadowsLock)
        {
            if (_disposed)
                return;

            _disposed = true;
        }

        _contributors.Remove(_contributor);
        _store.Changed -= OnStoreChanged;
        _harmony.UnpatchAll(_harmonyId);

        lock (_shadowsLock)
        {
            foreach (var shadow in _keys.Keys)
                _interop.RemovePropertyChangedHandler(shadow, _shadowChangedHandler);

            _shadows.Clear();
            _keys.Clear();
        }

        // Stop the tone of an alert of the plugin, and draw the labels and the strips without its alerts
        Refresh();
    }

    // The contributor: the shadows of the alerts of the callsign, in the sequence of the store
    IEnumerable<object> GetShadows(string callsign)
    {
        var alerts = _store.GetAlerts(callsign);
        if (alerts.Count == 0)
            return [];

        var shadows = new List<object>(alerts.Count);
        foreach (var alert in alerts)
        {
            // A new alert has its shadow after the Changed event of the store
            if (_shadows.TryGetValue(alert.Key, out var shadow))
                shadows.Add(shadow);
        }

        return shadows;
    }

    IEnumerable<object> GetAllShadows() =>
        _store.Alerts.Select(a => _shadows.TryGetValue(a.Key, out var shadow) ? shadow : null).OfType<object>().ToList();

    // The contributor: the priority of the most urgent alert that makes a tone, or 0
    int GetTonePriority()
    {
        var audibleCallsigns = GetAudibleCallsigns();
        return _store.GetAuralPriority(alert => audibleCallsigns.Contains(alert.Callsign)) is { } priority ? (int)priority : 0;
    }

    void OnStoreChanged(object? sender, AlertsChangedEventArgs e)
    {
        try
        {
            foreach (var change in e.Changes)
                SyncShadow(change.Alert.Key);

            Refresh();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Cannot show the change of the alerts");
        }
    }

    // Makes the shadow the same as the alert in the store. The events of two threads can be in a different sequence, so
    // the shadow is made from the current alert, and not from the event.
    void SyncShadow(AlertKey key)
    {
        lock (_shadowsLock)
        {
            if (_disposed)
                return;

            var alert = _store.Find(key);
            if (alert is null)
            {
                if (_shadows.TryRemove(key, out var removed))
                {
                    _keys.TryRemove(removed, out _);
                    _interop.RemovePropertyChangedHandler(removed, _shadowChangedHandler);
                }

                return;
            }

            var type = alert.Style == AlertStyle.Emergency ? PluginEmergencyType : PluginWarningType;
            var priority = (AlertPriorities)alert.Priority;

            if (_shadows.TryGetValue(key, out var shadow))
            {
                _interop.Update(shadow, type, priority, alert.CanCancel, alert.Text, alert.Inhibited, alert.Cancelled);
                return;
            }

            shadow = _interop.CreateAlert(type, priority, alert.CanCancel, alert.Text);
            _interop.Update(shadow, type, priority, alert.CanCancel, alert.Text, alert.Inhibited, alert.Cancelled);
            _keys[shadow] = key;
            _shadows[key] = shadow;
            _interop.AddPropertyChangedHandler(shadow, _shadowChangedHandler);
        }
    }

    // vatSys calls Inhibit or Cancel on the shadow when the controller clicks the alert in the label. This is on the UI
    // thread: an exception here stops vatSys.
    void OnShadowChanged(object? sender, EventArgs e)
    {
        try
        {
            if (sender is not null && _keys.TryGetValue(sender, out var key))
                _store.SetState(key, _interop.IsInhibited(sender), _interop.IsCancelled(sender));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Cannot inhibit or cancel the alert");
        }
    }

    // As vatSys does when one of its alerts changes: update the tone, and draw the strips again. A plugin alert can
    // change at any time, so the labels are drawn again too.
    void Refresh()
    {
        try
        {
            _interop.UpdateAuralAlerts();
            _interop.RaiseAlertsChanged();
            MMI.InvokeOnGUI(() => MMI.RequestRedraw());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Cannot show the change of the alerts of {Owner}", _owner);
        }
    }

    // The callsigns of the alerts of the plugin that make a tone: the aircraft that the controller has jurisdiction of.
    // Each FDR and radar track is checked once, because vatSys calls this for each track change.
    HashSet<string> GetAudibleCallsigns()
    {
        var audible = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var wanted = new HashSet<string>(
            _store.Alerts.Where(a => !a.Inhibited && !a.Cancelled).Select(a => a.Callsign),
            StringComparer.OrdinalIgnoreCase);

        if (wanted.Count == 0)
            return audible;

        foreach (var fdr in FDP2.GetFDRs)
        {
            if (fdr.Callsign is { } callsign && wanted.Contains(callsign) && VatSysAlertInterop.IsAudible(MMI.FindTrack(fdr)))
                audible.Add(callsign);
        }

        foreach (var radarTrack in RDP.RadarTracks)
        {
            if (radarTrack.ActualAircraft?.Callsign is { } callsign
                && wanted.Contains(callsign)
                && VatSysAlertInterop.IsAudible(MMI.FindTrack(radarTrack)))
                audible.Add(callsign);
        }

        return audible;
    }
}
