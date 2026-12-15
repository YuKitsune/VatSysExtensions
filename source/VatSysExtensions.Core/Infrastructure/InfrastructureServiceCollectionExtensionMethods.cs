using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace VatSysExtensions.Core.Infrastructure;

public static class InfrastructureServiceCollectionExtensionMethods
{
    /// <summary>
    /// Registers <see cref="TimeProvider.System"/> as the <see cref="TimeProvider"/>. To use a different time (for
    /// example, in tests), register a different <see cref="TimeProvider"/> first.
    /// </summary>
    /// <param name="services">The service collection to add the services to.</param>
    public static IServiceCollection AddTimeProvider(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    /// <summary>
    /// Registers <see cref="IClock"/>.
    /// </summary>
    /// <param name="services">The service collection to add the services to.</param>
    [Obsolete("Use System.TimeProvider. Register it with AddTimeProvider.")]
    public static IServiceCollection AddClock(this IServiceCollection services)
    {
        services.TryAddSingleton<IClock, SystemClock>();
        return services;
    }
}
