# vatSys Extensions Alerts

Custom alerts for vatSys plugins. vatSys shows them in the labels and the strips with its own alerts (STCA, CLAM, EMG, and the others), and plays their tones.

```shell
dotnet add package VatSysExtensions.Alerts
```

## Activate an alert

Register the alert service with the name of your plugin. Use a reverse DNS name, for example the ID of the extension. Each plugin must have a different name: if two plugins use the same name, only the alerts of the plugin that started last are shown, and the library logs a warning. The name is also in the log entries of the library.

```csharp
public void ConfigureExtension(IServiceCollection services, ExtensionContext context)
{
    services.AddAlertService("dev.example.my-plugin");
}

public Task StartAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
{
    var alerts = serviceProvider.GetRequiredService<IAlertService>();
    alerts.Start();

    alerts.Activate(new CustomAlert("hold-QFA1", "QFA1", "HOLD", AlertPriority.P3));
    return Task.CompletedTask;
}
```

The label of QFA1 shows `HOLD` in the warning colour, its strip has the warning border, and vatSys plays the P3 tone. As for the alerts of vatSys, the tone plays only for an aircraft that the controller has jurisdiction of (also ghost jurisdiction, and a handover in or out), and only for the most urgent alert of vatSys and all the plugins. The service provider disposes the service when the extension stops, and the service deactivates the alerts of the plugin.

`Start` does not fail if the library cannot patch vatSys (for example, after an update of vatSys that it does not support). It logs the error, and the service works, but vatSys does not show the alerts.

| Property | Description |
|---|---|
| `Id` | Identifies the alert among the alerts of your plugin. Activate an alert with the same ID to change it. |
| `Callsign` | The aircraft that shows the alert. For an alert on two aircraft, activate one alert for each aircraft. |
| `Text` | The text in the label. The warning label item is four characters wide, and the emergency label item three. |
| `Priority` | `P1` to `P4`. The priority selects the tone, and the label colours that the profile sets for each priority. |
| `Style` | `Warning` (the default) shows the alert as STCA, with the warning colour. `Emergency` shows it as EMG, with the emergency colour. |
| `CanCancel` | If true, the controller can cancel the alert after they inhibit it. A cancelled alert is not shown. |

`Deactivate(id)` deactivates one alert, and `DeactivateAll()` all the alerts of your plugin.

## Inhibit and cancel

The controller inhibits an alert when they click it in the label (for example, a middle-click): the tone stops, and the strip has no border. A change of the content does not change the state: an inhibited alert stays inhibited, as in vatSys. To make the tone again, deactivate the alert, then activate it.

`StateChanged` tells your plugin when the controller inhibits or cancels one of its alerts. `GetState(id)` gives the current state.

```csharp
alerts.StateChanged += (sender, e) =>
{
    if (e.State.Inhibited)
        logger.LogInformation("The controller acknowledged {Id}", e.Id);
};
```

The event occurs on the thread that changed the alert, usually the UI thread of vatSys.

## How it works

```mermaid
flowchart LR
    V[vatSys alerts] --> Q
    A[Plugin A alerts] --> Q
    B[Plugin B alerts] --> Q
    Q[GetAlerts, HasAlert, tone] --> L[Labels, strips, and tones]
```

The library does not replace the alert system of vatSys: vatSys keeps its own alerts, and each plugin adds its alerts to them.

1. Each plugin merges its own copy of the library, and the copy patches vatSys with [Harmony](https://github.com/pardeike/Harmony).
2. Each plugin adds itself to a list in a data slot of the AppDomain. The list has only .NET Framework types, so that every copy can read it, also a copy of a different version.
3. When vatSys asks for the alerts of an aircraft (`Alerts.GetAlerts` and `Alerts.HasAlert`, for its label or its strip), the patches add the alerts of all the plugins in the list, in the same sequence as vatSys: the alerts that are not inhibited first, then by priority.
4. When vatSys updates the tone (`Alerts.UpdateAuralAlerts`), the patches play the tone of the most urgent alert of vatSys and all the plugins.
5. vatSys draws the type of an alert in the label. The patch of `ASDControlDX.PaintLabel` draws the text of the alert in its place.

The patches of different copies can be on vatSys at the same time, and give the same result as one copy. So the plugins do not depend on each other: a plugin can start and stop at any time, and the plugins can use different versions of the library. While any plugin has its patches on vatSys, the alerts of all the plugins are shown.

If a plugin cannot patch vatSys (for example, after an update of vatSys that the library does not support), the library logs the error. The alerts of the plugin are still shown if another plugin patched vatSys. If only the label patch fails, the alerts are shown and make their tones, but a label shows the type of a plugin alert (a number) in place of its text.

### Other plugins that patch the alerts

The patches work together only with the patches of other copies of the library. When a plugin starts, the library logs a warning for each of these vatSys methods that another plugin also patches, with the Harmony ID of that plugin.

Do not install the Custom Alerts Extension with plugins that use this library. This library replaces it, and the two do not work together: the Custom Alerts Extension plays only the tones of its own alerts, so the alerts of the plugins make no tone.

## Packaging

Merge the library into your plugin assembly (for example, with ILRepack), as the other packages. Do not merge `0Harmony.dll`: keep it as a separate file next to your plugin assembly, because the copies of Harmony share their state through it.

The library references `vatSys.exe`. Set the `VatSysExePath` MSBuild property to the path of `vatSys.exe` if vatSys is not installed in the default location.
