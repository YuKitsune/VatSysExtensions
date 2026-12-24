namespace VatSysExtensions.Alerts;

/// <summary>
/// Activates and deactivates the alerts of a plugin. vatSys shows them in the labels and the strips with its own alerts,
/// and plays their tones.
/// </summary>
/// <remarks>
/// <para>
/// Call <see cref="Start"/> before the other methods. Dispose the service to deactivate the alerts of the plugin. The
/// service provider disposes it when the extension stops.
/// </para>
/// <para>
/// The methods are thread-safe. <see cref="StateChanged"/> occurs on the thread that changed the alert, usually the UI
/// thread of vatSys.
/// </para>
/// </remarks>
public interface IAlertService : IDisposable
{
    /// <summary>
    /// The name of the plugin, in the logs. If two plugins have the same name, only the alerts of the plugin that
    /// started last are shown.
    /// </summary>
    string Owner { get; }

    /// <summary>
    /// Connects the plugin to the alerts of vatSys. If vatSys cannot show the alerts (for example, after an update of
    /// vatSys that the library does not support), the service logs the error, and the methods still work.
    /// </summary>
    void Start();

    /// <summary>
    /// Activates the alert. If the plugin has an active alert with the same ID, changes it.
    /// </summary>
    /// <remarks>
    /// A change does not change the state of the alert: an inhibited alert stays inhibited, as in vatSys. To make a tone
    /// again, deactivate the alert, then activate it.
    /// </remarks>
    /// <exception cref="ArgumentException">The alert has no ID, callsign, or text, or its priority or style is not valid.</exception>
    /// <exception cref="InvalidOperationException"><see cref="Start"/> was not called.</exception>
    /// <exception cref="ObjectDisposedException">The service is disposed.</exception>
    void Activate(CustomAlert alert);

    /// <summary>
    /// Deactivates the alert.
    /// </summary>
    /// <returns>False if the plugin has no active alert with the ID.</returns>
    /// <exception cref="InvalidOperationException"><see cref="Start"/> was not called.</exception>
    /// <exception cref="ObjectDisposedException">The service is disposed.</exception>
    bool Deactivate(string id);

    /// <summary>
    /// Deactivates all the alerts of the plugin.
    /// </summary>
    /// <exception cref="InvalidOperationException"><see cref="Start"/> was not called.</exception>
    /// <exception cref="ObjectDisposedException">The service is disposed.</exception>
    void DeactivateAll();

    /// <summary>
    /// The state of the alert. Null if the plugin has no active alert with the ID.
    /// </summary>
    AlertState? GetState(string id);

    /// <summary>
    /// The controller inhibited or cancelled an alert of the plugin, or did the opposite.
    /// </summary>
    event EventHandler<AlertStateChangedEventArgs>? StateChanged;
}
