using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using VatSysExtensions.Infrastructure;

namespace VatSysExtensions.BackgroundWork;

public static class BackgroundWorkServiceCollectionExtensionMethods
{
    /// <summary>
    /// Registers <see cref="WorkQueue"/> and <see cref="IClock"/>.
    /// The queue uses the registered <see cref="IErrorWindow"/>, or <see cref="NullErrorWindow"/> if no error
    /// reporter is registered.
    /// </summary>
    /// <param name="services">The service collection to add the services to.</param>
    public static IServiceCollection AddWorkQueue(this IServiceCollection services)
    {
        services.AddClock();
        services.TryAddSingleton(serviceProvider => new WorkQueue(
            serviceProvider.GetErrorWindowOrDefault(),
            serviceProvider.GetRequiredService<ILogger<WorkQueue>>(),
            serviceProvider.GetRequiredService<IClock>()));

        return services;
    }
}
