using Microsoft.Extensions.Logging;
using VatSysExtensions.Alerts.Internal;
using VatSysExtensions.Alerts.VatSys;

namespace VatSysExtensions.Alerts;

/// <summary>
/// The <see cref="IAlertService"/> of a plugin.
/// </summary>
/// <remarks>
/// The alerts of the plugin are in its own <see cref="AlertStore"/>. The <see cref="AlertsBridge"/> shows them in vatSys,
/// with the alerts of vatSys and of the other plugins.
/// </remarks>
sealed class AlertService : IAlertService
{
    readonly AlertStore _store = new();
    readonly Func<AlertStore, string, ILogger, IDisposable> _startBridge;
    readonly ILogger _logger;
    readonly object _lock = new();

    IDisposable? _bridge;
    bool _started;
    bool _disposed;

    public AlertService(string owner, ILogger<AlertService> logger)
        : this(owner, logger, AlertsBridge.Start)
    {
    }

    /// <param name="owner">The owner name of the plugin.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="startBridge">
    /// Shows the alerts of the store in vatSys, and returns an object that stops it. Throws an exception if it cannot.
    /// </param>
    internal AlertService(string owner, ILogger logger, Func<AlertStore, string, ILogger, IDisposable> startBridge)
    {
        if (string.IsNullOrWhiteSpace(owner))
            throw new ArgumentException("The owner name is empty.", nameof(owner));

        Owner = owner.Trim();
        _logger = logger;
        _startBridge = startBridge;
    }

    public string Owner { get; }

    public event EventHandler<AlertStateChangedEventArgs>? StateChanged;

    public void Start()
    {
        lock (_lock)
        {
            ThrowIfDisposed();
            if (_started)
                return;

            _store.Changed += OnStoreChanged;
            _started = true;

            // The plugin can use its alerts also if vatSys cannot show them
            try
            {
                _bridge = _startBridge(_store, Owner, _logger);
                _logger.LogInformation("Started the alerts of {Owner}", Owner);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Cannot show the alerts of {Owner} in vatSys", Owner);
            }
        }
    }

    public void Activate(CustomAlert alert)
    {
        if (alert is null)
            throw new ArgumentNullException(nameof(alert));

        var id = Validate(alert.Id, nameof(CustomAlert.Id));
        var callsign = Validate(alert.Callsign, nameof(CustomAlert.Callsign));
        var text = Validate(alert.Text, nameof(CustomAlert.Text));

        if (!Enum.IsDefined(typeof(AlertPriority), alert.Priority))
            throw new ArgumentException($"Alert {id} has the priority {(int)alert.Priority}. Use P1, P2, P3, or P4.", nameof(alert));

        if (!Enum.IsDefined(typeof(AlertStyle), alert.Style))
            throw new ArgumentException($"Alert {id} has the style {(int)alert.Style}. Use Warning or Emergency.", nameof(alert));

        ThrowIfNotStarted();
        _store.Activate(new AlertRecord
        {
            Key = new AlertKey(Owner, id),
            Callsign = callsign,
            Text = text,
            Priority = alert.Priority,
            Style = alert.Style,
            CanCancel = alert.CanCancel,
        });
    }

    public bool Deactivate(string id)
    {
        ThrowIfNotStarted();
        return !string.IsNullOrWhiteSpace(id) && _store.Deactivate(new AlertKey(Owner, id.Trim()));
    }

    public void DeactivateAll()
    {
        ThrowIfNotStarted();
        _store.DeactivateAll(Owner);
    }

    public AlertState? GetState(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;

        return _store.Find(new AlertKey(Owner, id.Trim())) is { } alert
            ? new AlertState(alert.Inhibited, alert.Cancelled)
            : null;
    }

    /// <summary>
    /// Removes the alerts of the plugin from vatSys.
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
                return;

            _disposed = true;
            if (!_started)
                return;

            _store.Changed -= OnStoreChanged;
            _store.DeactivateAll(Owner);

            try
            {
                _bridge?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Cannot remove the alerts of {Owner} from vatSys", Owner);
            }

            _bridge = null;
            _logger.LogInformation("Stopped the alerts of {Owner}", Owner);
        }
    }

    // On the thread that changed the store: the UI thread when the controller clicks the alert in the label
    void OnStoreChanged(object? sender, AlertsChangedEventArgs e)
    {
        foreach (var change in e.Changes)
        {
            if (change.Kind != AlertChangeKind.StateChanged)
                continue;

            var alert = change.Alert;
            try
            {
                StateChanged?.Invoke(this, new AlertStateChangedEventArgs(alert.Key.Id, new AlertState(alert.Inhibited, alert.Cancelled)));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "A handler of StateChanged failed for the alert {Id}", alert.Key.Id);
            }
        }
    }

    static string Validate(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"The alert has no {name}.", "alert");

        return value!.Trim();
    }

    void ThrowIfNotStarted()
    {
        ThrowIfDisposed();
        if (!_started)
            throw new InvalidOperationException("Call Start before you change the alerts.");
    }

    void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(AlertService));
    }
}
