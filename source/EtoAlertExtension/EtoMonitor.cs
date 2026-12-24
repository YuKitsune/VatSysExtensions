using Microsoft.Extensions.Logging;
using vatsys;
using VatSysExtensions.Alerts;

namespace EtoAlertExtension;

/// <summary>
/// Raises a P4 "ETO" alert on an aircraft when the pilot estimate (PETO) of a waypoint differs from the estimate of vatSys
/// (ETO) by more than <see cref="EtoSettings.Threshold"/>, and shows the ETO of that waypoint on the strip in the warning
/// colour.
/// </summary>
/// <remarks>
/// <para>
/// vatSys defines an ETO alert type, but does not raise it. See <see cref="PetoDifferences"/> for how the PETO is compared
/// with the ETO. The aircraft has one alert, for all its waypoints with a different PETO. The alert stays active until no
/// waypoint has one: the aircraft passes the waypoint, the controller clears the PETO, or a new PETO is within the
/// threshold.
/// </para>
/// <para>
/// The <see cref="IAlertService"/> shows the alert in the label, draws the strip border, and plays the tone. The monitor
/// colours the ETOs with <see cref="EtoStripColours"/> for as long as the alert is active, also when the controller
/// inhibits or cancels it.
/// </para>
/// <para>
/// vatSys does not raise <see cref="FDP2.FDRsChanged"/> when it sets a PETO (<c>FDP2.SetPETO</c> changes the times
/// without events), only the next time it processes the FDR, which can be a minute later. So the monitor also checks all
/// the FDRs every <see cref="PollInterval"/>.
/// </para>
/// <para>
/// vatSys raises <see cref="FDP2.FDRsChanged"/> on its own threads, and the controller changes the alerts on the UI
/// thread, so the monitor locks its state.
/// </para>
/// </remarks>
sealed class EtoMonitor(
    IAlertService alerts,
    EtoStripColours stripColours,
    EtoSettings settings,
    ILogger<EtoMonitor> logger) : IDisposable
{
    static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    readonly object _lock = new();
    Timer? _pollTimer;
    int _polling;

    // The waypoints with a different PETO, of each callsign with an active alert. The alert ID is the callsign.
    readonly Dictionary<string, string[]> _alerts = new(StringComparer.OrdinalIgnoreCase);

    bool _started;

    public void Start()
    {
        alerts.StateChanged += OnAlertStateChanged;
        lock (_lock)
            _started = true;

        FDP2.FDRsChanged += OnFDRsChanged;
        foreach (var fdr in FDP2.GetFDRs)
            Update(fdr);

        _pollTimer = new Timer(_ => Poll(), null, PollInterval, PollInterval);

        logger.LogInformation("Started. The threshold is {Threshold} seconds", settings.ThresholdSeconds);

        // FDP2.SetPETO accepts a PETO that is less than 150 seconds from the ETO: the SETO becomes the PETO
        if (settings.ThresholdSeconds < 150)
        {
            logger.LogWarning(
                "The threshold is less than 150 seconds. vatSys accepts a PETO that is less than 150 seconds from its ETO, so the alert is raised for each PETO that differs by at least 150 seconds");
        }
    }

    public void Dispose()
    {
        _pollTimer?.Dispose();
        FDP2.FDRsChanged -= OnFDRsChanged;
        alerts.StateChanged -= OnAlertStateChanged;

        lock (_lock)
        {
            if (!_started)
                return;

            _started = false;
            _alerts.Clear();
            ShowStripColours();
            alerts.DeactivateAll();
        }
    }

    void OnFDRsChanged(object? sender, FDP2.FDRsChangedEventArgs e)
    {
        try
        {
            if (e?.Change is { } fdr)
                Update(fdr);
        }
        catch (Exception ex)
        {
            // An exception here would go to vatSys
            logger.LogError(ex, "Cannot check the PETOs of {Callsign}", e?.Change?.Callsign);
        }
    }

    // On a thread of the thread pool. Skips a tick if the last one has not finished.
    void Poll()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1)
            return;

        try
        {
            foreach (var fdr in FDP2.GetFDRs)
            {
                try
                {
                    Update(fdr);
                }
                catch (Exception ex)
                {
                    // For example, vatSys changed the route while it was read. The next tick reads it again.
                    logger.LogDebug(ex, "Cannot check the PETOs of {Callsign}", fdr.Callsign);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Cannot check the PETOs");
        }
        finally
        {
            Volatile.Write(ref _polling, 0);
        }
    }

    void Update(FDP2.FDR fdr)
    {
        var callsign = fdr.Callsign;
        if (string.IsNullOrWhiteSpace(callsign))
            return;

        // vatSys also raises the event when it deletes the FDR. A deleted FDR is not in the list.
        var waypoints = FDP2.GetFDRIndex(callsign) >= 0 ? PetoDifferences.Find(fdr.ParsedRoute, settings.Threshold) : [];

        lock (_lock)
        {
            if (!_started)
                return;

            var active = _alerts.TryGetValue(callsign, out var current);
            if (waypoints.Length == 0)
            {
                if (!active)
                    return;

                _alerts.Remove(callsign);
                alerts.Deactivate(callsign);
                logger.LogInformation("The PETOs of {Callsign} agree with vatSys. Deactivated the alert", callsign);
            }
            else
            {
                if (active && current!.SequenceEqual(waypoints, StringComparer.OrdinalIgnoreCase))
                    return;

                // The alert is the same for other waypoints. Only the ETOs on the strip change.
                _alerts[callsign] = waypoints;
                if (!active)
                {
                    alerts.Activate(new CustomAlert(callsign, callsign, "ETO", AlertPriority.P4));
                    logger.LogInformation(
                        "The PETO of {Callsign} differs from vatSys at {Waypoints}. Activated the alert",
                        callsign,
                        string.Join(", ", waypoints));
                }
            }

            ShowStripColours();
        }
    }

    // In the lock. The ETOs are coloured while the alert is active, also when the controller inhibits or cancels it.
    void ShowStripColours() => stripColours.Show(new Dictionary<string, string[]>(_alerts));

    void OnAlertStateChanged(object? sender, AlertStateChangedEventArgs e)
    {
        logger.LogInformation(
            "The controller changed the alert of {Callsign}. Inhibited: {Inhibited}. Cancelled: {Cancelled}",
            e.Id,
            e.State.Inhibited,
            e.State.Cancelled);
    }
}
