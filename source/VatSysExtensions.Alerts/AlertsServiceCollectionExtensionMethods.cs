using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace VatSysExtensions.Alerts;

public static class AlertsServiceCollectionExtensionMethods
{
    /// <summary>
    /// Registers <see cref="IAlertService"/>. Call <see cref="IAlertService.Start"/> before you activate alerts.
    /// </summary>
    /// <param name="services">The service collection to add the services to.</param>
    /// <param name="owner">
    /// The name of the plugin. Each plugin must have a different name: if two plugins have the same name, only the alerts
    /// of the plugin that started last are shown. Use a reverse DNS name, for example the ID of the extension
    /// (<c>dev.example.my-plugin</c>).
    /// </param>
    public static IServiceCollection AddAlertService(this IServiceCollection services, string owner)
    {
        services.TryAddSingleton<IAlertService>(serviceProvider =>
            new AlertService(owner, serviceProvider.GetRequiredService<ILogger<AlertService>>()));

        return services;
    }
}
