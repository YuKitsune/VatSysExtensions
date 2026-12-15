using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using VatSysExtensions.Core.Infrastructure;

namespace VatSysExtensions.Core.BackgroundWork;

public static class BackgroundWorkServiceCollectionExtensionMethods
{
    /// <summary>
    /// Registers <see cref="WorkQueue"/> and <see cref="TimeProvider"/>. The queue logs the errors from the work items.
    /// </summary>
    /// <param name="services">The service collection to add the services to.</param>
    public static IServiceCollection AddWorkQueue(this IServiceCollection services)
    {
        services.AddTimeProvider();
        services.TryAddSingleton(serviceProvider => new WorkQueue(
            serviceProvider.GetRequiredService<ILogger<WorkQueue>>(),
            serviceProvider.GetRequiredService<TimeProvider>()));

        return services;
    }
}
