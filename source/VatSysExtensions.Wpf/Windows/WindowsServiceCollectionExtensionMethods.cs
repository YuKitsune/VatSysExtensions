using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VatSysExtensions.Core;

namespace VatSysExtensions.Windows;

public static class WindowsServiceCollectionExtensionMethods
{
    /// <summary>
    /// Registers <see cref="WindowManager"/> and <see cref="IGuiInvoker"/>.
    /// They use the registered <see cref="IErrorWindow"/>, or <see cref="NullErrorWindow"/> if no error window
    /// is registered.
    /// </summary>
    /// <param name="services">The service collection to add the services to.</param>
    public static IServiceCollection AddWindowManager(this IServiceCollection services)
    {
        services.TryAddSingleton<IGuiInvoker>(serviceProvider => new GuiInvoker(
            serviceProvider.GetErrorWindowOrDefault()));

        services.TryAddSingleton(serviceProvider => new WindowManager(
            serviceProvider.GetRequiredService<IGuiInvoker>(),
            serviceProvider.GetErrorWindowOrDefault()));

        return services;
    }
}
