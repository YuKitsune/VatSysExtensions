using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;
using vatsys;

namespace VatSysExtensions.Alerts.VatSys;

/// <summary>
/// Access to the vatSys alert classes. <c>vatsys.Alert</c>, <c>vatsys.Alerts</c>, and most of <c>vatsys.Audio</c> are
/// internal, so they are found by their names.
/// </summary>
/// <remarks>
/// All the members are found when the first plugin starts. If vatSys changes one of them, the alerts are not shown, and
/// nothing fails later while vatSys runs.
/// </remarks>
sealed class VatSysAlertInterop
{
    static readonly Lazy<VatSysAlertInterop> SharedInstance = new(() => new VatSysAlertInterop());

    readonly ConstructorInfo _alertConstructor;
    readonly AccessTools.FieldRef<object, string> _name;
    readonly AccessTools.FieldRef<object, AlertTypes> _type;
    readonly AccessTools.FieldRef<object, AlertPriorities> _priority;
    readonly AccessTools.FieldRef<object, bool> _inhibited;
    readonly AccessTools.FieldRef<object, bool> _cancelled;
    readonly AccessTools.FieldRef<object, bool> _canCancel;
    readonly AccessTools.FieldRef<object, Track> _track;
    readonly AccessTools.FieldRef<object, Track> _track2;
    readonly MethodInfo _addPropertyChanged;
    readonly MethodInfo _removePropertyChanged;
    readonly Func<IList> _newAlertList;

    readonly FieldInfo _alertsInstance;
    readonly FieldInfo _alertsList;
    readonly FieldInfo _alertsLock;
    readonly FieldInfo _alertsChangedEvent;
    readonly MethodInfo _updateAuralAlerts;

    readonly FieldInfo _audioInstance;
    readonly MethodInfo _playAlert;
    readonly MethodInfo _stopAlert;

    VatSysAlertInterop()
    {
        AlertType = RequireType("vatsys.Alert");
        AlertsType = RequireType("vatsys.Alerts");
        var audioType = typeof(Audio);

        _alertConstructor = AccessTools.Constructor(
                AlertType,
                [typeof(Track), typeof(AlertTypes), typeof(AlertPriorities), typeof(bool), typeof(string)])
            ?? throw Missing("vatsys.Alert constructor (Track, AlertTypes, AlertPriorities, bool, string)");

        _name = FieldRef<string>(AlertType, "name");
        _type = FieldRef<AlertTypes>(AlertType, "type");
        _priority = FieldRef<AlertPriorities>(AlertType, "priority");
        _inhibited = FieldRef<bool>(AlertType, "inhibited");
        _cancelled = FieldRef<bool>(AlertType, "cancelled");
        _canCancel = FieldRef<bool>(AlertType, "canCancel");
        _track = FieldRef<Track>(AlertType, "aircraft");
        _track2 = FieldRef<Track>(AlertType, "aircraft2");
        _addPropertyChanged = RequireMethod(AlertType, "add_PropertyChanged");
        _removePropertyChanged = RequireMethod(AlertType, "remove_PropertyChanged");

        var listType = typeof(List<>).MakeGenericType(AlertType);
        _newAlertList = Expression.Lambda<Func<IList>>(Expression.New(listType)).Compile();

        _alertsInstance = RequireField(AlertsType, "Instance");
        _alertsList = RequireField(AlertsType, "aircraftAlerts");
        _alertsLock = RequireField(AlertsType, "alertLock");
        _alertsChangedEvent = RequireField(AlertsType, "AlertsChanged");
        _updateAuralAlerts = RequireMethod(AlertsType, "UpdateAuralAlerts");

        _audioInstance = RequireField(audioType, "Instance");
        _playAlert = RequireMethod(audioType, "PlayAlert", typeof(AlertPriorities));
        _stopAlert = RequireMethod(audioType, "StopAlert");

        AlertTypeGetter = AccessTools.PropertyGetter(AlertType, "Type") ?? throw Missing("vatsys.Alert.Type");
        PaintLabel = RequireMethod(RequireType("vatsys.ASDControlDX"), "PaintLabel");
    }

    /// <summary>
    /// The interop of this copy of the library.
    /// </summary>
    /// <exception cref="MissingMemberException">A vatSys member is not found (for example, after a vatSys update).</exception>
    public static VatSysAlertInterop Shared => SharedInstance.Value;

    public Type AlertType { get; }
    public Type AlertsType { get; }
    public MethodInfo AlertTypeGetter { get; }
    public MethodInfo PaintLabel { get; }

    // vatsys.Alert

    public object CreateAlert(AlertTypes type, AlertPriorities priority, bool canCancel, string name) =>
        // A plugin alert has no track. See AlertsBridge.
        _alertConstructor.Invoke([null, type, priority, canCancel, name]);

    public string GetName(object alert) => _name(alert);
    public AlertTypes GetAlertType(object alert) => _type(alert);
    public AlertPriorities GetPriority(object alert) => _priority(alert);
    public bool IsInhibited(object alert) => _inhibited(alert);
    public bool IsCancelled(object alert) => _cancelled(alert);
    public Track? GetTrack(object alert) => _track(alert);
    public Track? GetTrack2(object alert) => _track2(alert);

    /// <summary>
    /// Changes the alert without its PropertyChanged event.
    /// </summary>
    public void Update(
        object alert,
        AlertTypes type,
        AlertPriorities priority,
        bool canCancel,
        string name,
        bool inhibited,
        bool cancelled)
    {
        _type(alert) = type;
        _priority(alert) = priority;
        _canCancel(alert) = canCancel;
        _name(alert) = name;
        _inhibited(alert) = inhibited;
        _cancelled(alert) = cancelled;
    }

    // vatSys raises PropertyChanged when the controller inhibits or cancels the alert
    public void AddPropertyChangedHandler(object alert, EventHandler handler) =>
        _addPropertyChanged.Invoke(alert, [handler]);

    public void RemovePropertyChangedHandler(object alert, EventHandler handler) =>
        _removePropertyChanged.Invoke(alert, [handler]);

    /// <summary>
    /// A new <c>List&lt;vatsys.Alert&gt;</c>, for the methods that return <c>IList&lt;vatsys.Alert&gt;</c>.
    /// </summary>
    public IList NewAlertList() => _newAlertList();

    // vatsys.Alerts

    object? AlertsInstance => _alertsInstance.GetValue(null);

    /// <summary>
    /// A copy of the alerts of vatSys.
    /// </summary>
    public IReadOnlyList<object> GetVatSysAlerts()
    {
        if (AlertsInstance is not { } alerts)
            return [];

        lock (_alertsLock.GetValue(null))
            return ((IList)_alertsList.GetValue(alerts)).Cast<object>().ToList();
    }

    /// <summary>
    /// Calls <c>Alerts.UpdateAuralAlerts</c>, with the patches: vatSys plays the tone of the most urgent alert of vatSys
    /// and the plugins.
    /// </summary>
    public void UpdateAuralAlerts()
    {
        if (AlertsInstance is { } alerts)
            _updateAuralAlerts.Invoke(alerts, []);
    }

    /// <summary>
    /// Raises <c>Alerts.AlertsChanged</c>. The strip bays draw again when it occurs.
    /// </summary>
    public void RaiseAlertsChanged()
    {
        if (AlertsInstance is not { } alerts)
            return;

        var handler = (EventHandler?)_alertsChangedEvent.GetValue(alerts);
        handler?.Invoke(alerts, EventArgs.Empty);
    }

    // vatsys.Audio

    /// <summary>
    /// Plays the tone of the priority, or stops the tone if the priority is null. Does the same as the end of
    /// <c>Alerts.UpdateAuralAlerts</c>.
    /// </summary>
    public void SetTone(AlertPriorities? priority)
    {
        if (_audioInstance.GetValue(null) is not { } audio)
            return;

        if (priority is { } p)
        {
            if (Audio.AlertPlaying && Audio.AlertPriority == p)
                return;

            if (Audio.AlertPlaying)
                _stopAlert.Invoke(audio, []);

            _playAlert.Invoke(audio, [p]);
        }
        else if (Audio.AlertPlaying)
        {
            _stopAlert.Invoke(audio, []);
        }
    }

    // The same as Alerts.IsMakeSoundState: vatSys makes a tone only for the aircraft that the controller has
    // jurisdiction of
    public static bool IsAudible(Track? track) =>
        track?.State is MMI.HMIStates.Jurisdiction
            or MMI.HMIStates.GhostJurisdiction
            or MMI.HMIStates.HandoverIn
            or MMI.HMIStates.HandoverOut;

    // The callsign of the FDR, or of the aircraft of a radar track that has no FDR
    public static string? GetCallsign(Track? track) =>
        track is null ? null : track.GetFDR(includeASMGCS: true)?.Callsign ?? track.GetRadarTrack()?.ActualAircraft?.Callsign;

    static Type RequireType(string name) =>
        AccessTools.TypeByName(name) ?? throw Missing(name);

    static FieldInfo RequireField(Type type, string name) =>
        AccessTools.Field(type, name) ?? throw Missing($"{type.FullName}.{name}");

    static MethodInfo RequireMethod(Type type, string name, params Type[] parameters) =>
        (parameters.Length == 0 ? AccessTools.Method(type, name) : AccessTools.Method(type, name, parameters))
        ?? throw Missing($"{type.FullName}.{name}");

    static AccessTools.FieldRef<object, T> FieldRef<T>(Type type, string name)
    {
        RequireField(type, name);
        return AccessTools.FieldRefAccess<T>(type, name);
    }

    static MissingMemberException Missing(string member) =>
        new($"Cannot find {member} in vatSys. This version of vatSys is not supported.");
}
