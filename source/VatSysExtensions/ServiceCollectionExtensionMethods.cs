using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VatSysExtensions.Infrastructure;

namespace VatSysExtensions;

public static class ServiceCollectionExtensionMethods
{
    /// <summary>
    /// Registers <see cref="IErrorWindow"/> and <see cref="IClock"/>.
    /// </summary>
    /// <param name="services">The service collection to add the services to.</param>
    /// <param name="pluginName">The name that shows with the errors in the vatSys error window.</param>
    public static IServiceCollection AddErrorWindow(this IServiceCollection services, string pluginName)
    {
        services.AddClock();
        services.TryAddSingleton<IErrorWindow>(serviceProvider => new ErrorWindow(
            pluginName,
            serviceProvider.GetRequiredService<IClock>()));

        return services;
    }

    /// <summary>
    /// Gets the registered <see cref="IErrorWindow"/>, or <see cref="NullErrorWindow"/> if no error window is
    /// registered.
    /// </summary>
    /// <param name="serviceProvider">The service provider that has the error window.</param>
    internal static IErrorWindow GetErrorWindowOrDefault(this IServiceProvider serviceProvider)
    {
        return serviceProvider.GetService<IErrorWindow>() ?? NullErrorWindow.Instance;
    }
}
