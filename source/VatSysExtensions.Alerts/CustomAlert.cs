namespace VatSysExtensions.Alerts;

/// <summary>
/// The priority of an alert. P1 is the most urgent. The priority selects the aural tone, and the label colours that the
/// profile sets for each priority. The values are the same as <c>vatsys.AlertPriorities</c>.
/// </summary>
public enum AlertPriority
{
    P1 = 1,
    P2 = 2,
    P3 = 3,
    P4 = 4,
}

/// <summary>
/// How vatSys shows the alert.
/// </summary>
public enum AlertStyle
{
    /// <summary>
    /// Shown in the warning label item (like STCA or CLAM), with the warning colour on the label and the strip border.
    /// </summary>
    Warning,

    /// <summary>
    /// Shown in the emergency label item (like EMG or RAD), with the emergency colour on the label and the strip border.
    /// </summary>
    Emergency,
}

/// <summary>
/// An alert on an aircraft.
/// </summary>
/// <param name="Id">
/// Identifies the alert among the alerts of the plugin. Activate an alert with the same ID to change it, and use the ID to
/// deactivate it. Other plugins can use the same IDs.
/// </param>
/// <param name="Callsign">
/// The aircraft that shows the alert. For an alert on two aircraft (for example, a conflict), activate one alert for each
/// aircraft.
/// </param>
/// <param name="Text">
/// The text in the label. The warning label item is four characters wide, and the emergency label item three.
/// </param>
/// <param name="Priority">The priority of the alert.</param>
public sealed record CustomAlert(string Id, string Callsign, string Text, AlertPriority Priority)
{
    public AlertStyle Style { get; init; } = AlertStyle.Warning;

    /// <summary>
    /// If true, the controller can cancel the alert after they inhibit it. A cancelled alert is not shown.
    /// </summary>
    public bool CanCancel { get; init; }
}

/// <summary>
/// The state that the controller gave an alert.
/// </summary>
/// <param name="Inhibited">The controller acknowledged the alert. It makes no tone, and has no border.</param>
/// <param name="Cancelled">
/// The controller removed the alert from the display. It stays active until the plugin deactivates it.
/// </param>
public readonly record struct AlertState(bool Inhibited, bool Cancelled);

/// <summary>
/// The controller inhibited or cancelled an alert, or did the opposite.
/// </summary>
public sealed class AlertStateChangedEventArgs(string id, AlertState state) : EventArgs
{
    /// <summary>
    /// The ID of the alert.
    /// </summary>
    public string Id { get; } = id;

    /// <summary>
    /// The state of the alert when the event was raised.
    /// </summary>
    public AlertState State { get; } = state;
}
