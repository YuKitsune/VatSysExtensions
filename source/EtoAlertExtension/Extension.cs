using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VatSysExtensions.Alerts;
using VatSysExtensions.Core;
using VatSysExtensions.Hosting;

namespace EtoAlertExtension;

/// <summary>
/// An example extension of VatSysExtensions.Alerts. See <see cref="EtoMonitor"/>.
/// </summary>
public class Extension : IExtension
{
#if DEBUG
    public const string Name = "ETO Alert - Debug";
#else
    public const string Name = "ETO Alert";
#endif

    /// <summary>
    /// The ID of the extension, and the owner name of its alerts. Keep it the same as the ID in extension.json.
    /// </summary>
    public const string Id = "dev.eoinmotherway.eto-alert";

    // The actions that undo the start, in the opposite sequence of the start
    readonly Stack<Action> _stopActions = new();

    public void ConfigureExtension(IServiceCollection services, ExtensionContext context)
    {
        // The settings file is next to the assembly
        var settingsPath = Path.Combine(Path.GetDirectoryName(context.AssemblyPath)!, EtoSettings.FileName);

        services
            .AddErrorWindow(Name)
            .AddAlertService(Id)
            .AddSingleton(EtoSettings.Load(settingsPath))
            .AddSingleton<EtoStripColours>()
            .AddSingleton<EtoMonitor>();
    }

    public Task StartAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        try
        {
            // The service provider disposes the alert service when the extension stops: the alerts are deactivated
            serviceProvider.GetRequiredService<IAlertService>().Start();

            // The alerts work without the colour of the ETO, so an error here does not stop the extension
            var stripColours = serviceProvider.GetRequiredService<EtoStripColours>();
            try
            {
                stripColours.Start();
                _stopActions.Push(stripColours.Dispose);
            }
            catch (Exception ex)
            {
                serviceProvider.GetRequiredService<ILogger<Extension>>()
                    .LogError(ex, "Cannot patch the strips. The ETO on the strip does not show the alert colour");
            }

            var monitor = serviceProvider.GetRequiredService<EtoMonitor>();
            monitor.Start();
            _stopActions.Push(monitor.Dispose);
        }
        catch
        {
            Stop();
            throw;
        }

        serviceProvider.GetRequiredService<ILogger<Extension>>().LogInformation("{Name} started", Name);
        return Task.CompletedTask;
    }

    public Task StopAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        Stop();
        return Task.CompletedTask;
    }

    void Stop()
    {
        while (_stopActions.Count > 0)
            _stopActions.Pop()();
    }
}
