namespace VatSysExtensions.Alerts.Internal;

/// <summary>
/// Identifies an alert.
/// </summary>
/// <param name="Owner">The owner name of the plugin that activated the alert.</param>
/// <param name="Id">The ID that the owner gave the alert.</param>
sealed record AlertKey(string Owner, string Id)
{
    public override string ToString() => $"{Owner}/{Id}";
}

/// <summary>
/// An active alert of a plugin, in its <see cref="AlertStore"/>.
/// </summary>
sealed record AlertRecord
{
    public required AlertKey Key { get; init; }

    /// <summary>
    /// The text in the label item. vatSys uses four characters for a warning and three for an emergency.
    /// </summary>
    public required string Text { get; init; }

    public required AlertPriority Priority { get; init; }

    public AlertStyle Style { get; init; } = AlertStyle.Warning;

    /// <summary>
    /// If true, the controller can cancel the alert after they inhibit it. A cancelled alert is not shown.
    /// </summary>
    public bool CanCancel { get; init; }

    /// <summary>
    /// The aircraft that shows the alert.
    /// </summary>
    public required string Callsign { get; init; }

    /// <summary>
    /// The controller acknowledged the alert. It does not make a tone, and has no border.
    /// </summary>
    public bool Inhibited { get; init; }

    /// <summary>
    /// The controller removed the alert from the display. It stays active until the owner deactivates it.
    /// </summary>
    public bool Cancelled { get; init; }

    /// <summary>
    /// The sequence of activation. The alerts with the same priority are in this sequence, as in vatSys.
    /// </summary>
    public long Sequence { get; init; }

    /// <summary>
    /// True if the aircraft with the callsign shows the alert.
    /// </summary>
    public bool IsFor(string? callsign) =>
        !string.IsNullOrEmpty(callsign) && string.Equals(Callsign, callsign, StringComparison.OrdinalIgnoreCase);

    // True if the alert shows the same thing. The state (inhibited and cancelled) and the sequence are not compared.
    internal bool HasSameContentAs(AlertRecord other) =>
        Key == other.Key
        && Text == other.Text
        && Priority == other.Priority
        && Style == other.Style
        && CanCancel == other.CanCancel
        && string.Equals(Callsign, other.Callsign, StringComparison.OrdinalIgnoreCase);
}

enum AlertChangeKind
{
    Activated,

    /// <summary>
    /// The owner activated the alert again with different content.
    /// </summary>
    Updated,

    /// <summary>
    /// The alert was inhibited or cancelled.
    /// </summary>
    StateChanged,

    Deactivated,
}

/// <param name="Kind">What changed.</param>
/// <param name="Alert">The alert after the change. For <see cref="AlertChangeKind.Deactivated"/>, the alert before it was removed.</param>
sealed record AlertChange(AlertChangeKind Kind, AlertRecord Alert);

sealed class AlertsChangedEventArgs(IReadOnlyList<AlertChange> changes) : EventArgs
{
    public IReadOnlyList<AlertChange> Changes { get; } = changes;
}
