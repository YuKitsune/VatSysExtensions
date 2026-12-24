# ETO Alert

An example extension of [`VatSysExtensions.Alerts`](../VatSysExtensions.Alerts).

When the pilot estimate (PETO) of a waypoint differs from the estimate of vatSys (ETO) by more than 150 seconds, the
extension raises a P4 alert with the text `ETO`. The label shows the alert, the strip has the warning border, vatSys
plays the P4 tone (for an aircraft in the jurisdiction of the controller), and the ETO of the waypoint on the strip has
the warning colour and no background. vatSys has an ETO alert type, but does not raise it.

## How it works

The extension checks the waypoints that the aircraft did not pass yet. If the PETO of one of them differs from the ETO by
more than the threshold, it activates an alert with the alert service:

```csharp
alerts.Activate(new CustomAlert(callsign, callsign, "ETO", AlertPriority.P4));
```

The aircraft has one alert, with the callsign as its ID, for all its waypoints with a different PETO. The extension
deactivates the alert when no waypoint has one: the aircraft passes the waypoint, the controller clears the PETO, a new
PETO is within the threshold, or the flight plan is deleted. See [`EtoMonitor.cs`](EtoMonitor.cs).

The extension checks a flight plan when vatSys raises `FDP2.FDRsChanged` for it, and checks all the flight plans every 2
seconds. vatSys does not raise the event when the controller or the pilot enters a PETO, only the next time it
processes the flight plan, which can be a minute later.

### The ETO of vatSys

vatSys does not calculate the ETO of a waypoint after the controller enters a PETO: the ETO of the waypoint becomes the
PETO. But vatSys keeps its ETO from that moment in the SETO of the waypoint, so the extension compares the PETO with the
SETO. See [`PetoDifferences.cs`](PetoDifferences.cs).

vatSys accepts a PETO that is less than 150 seconds from its ETO: the SETO becomes the PETO. So:

- A threshold of less than 150 seconds raises the alert for each PETO that vatSys does not accept: a difference of at
  least 150 seconds.
- If the controller enters a second PETO less than 150 seconds from the first, vatSys accepts it, and the alert stops.
  The ETO that vatSys had before the first PETO is no longer available.

### The ETO on the strip

The alert service does not colour strip items, so this extension patches the strips of vatSys with
[Harmony](https://github.com/pardeike/Harmony). See [`EtoStripColours.cs`](EtoStripColours.cs).

- vatSys draws the ETO item (`ETOP`) of a waypoint inverse when it has a PETO, and has colours for an ETO alert: the
  warning colour, with no background. vatSys does not raise the ETO alert, so it never uses these colours. The patch
  makes vatSys use them for the ETO of a waypoint with a different PETO.
- The ETO has the warning colour for as long as the alert is active, also when the controller inhibits or cancels
  the alert.
- If the patch does not work with a version of vatSys, the extension logs the error, and the alerts work without the
  colour.

## Settings

`settings.json` is next to the assembly, in the directory of the installed extension or plugin:

```json
{
  "ThresholdSeconds": 150
}
```

`ThresholdSeconds` is the difference between the PETO and the ETO, in seconds, above which the alert is raised. It must
be more than 0. Below 150, the alert is raised for each PETO that vatSys does not accept (see
[The ETO of vatSys](#the-eto-of-vatsys)). Without the file, the threshold is 150. To use a new threshold, reload the
extension in the Extension Manager.

A new install of the extension replaces the file.
