using System.Collections;
using System.Reflection;
using System.Windows;

namespace VatSysExtensionHost;

/// <summary>
/// Tells WPF which build of an extension to read the XAML resources from.
/// </summary>
/// <remarks>
/// <para>
/// WPF finds the assembly of a pack URI (for example, <c>/MyExtension;component/Styles.xaml</c>) by its name, and keeps
/// the result in a cache. The key of the cache is the name, the version, and the public key token that the URI has.
/// When a new assembly with the same name loads, WPF points the cache at the new assembly.
/// </para>
/// <para>
/// The extension host can load many builds of an extension, and they have the same name. Some extensions may not use
/// the <c>AssemblyVersion</c> property, so their pack URIs have no version. ILRepack also removes the version
/// from the URIs of the libraries that it merges. After the host starts a build that it loaded before, the cache
/// points at the build that loaded last. The views of the build then read the XAML of another build, and WPF throws
/// (for example, "The component ... does not have a resource identified by the URI ...").
/// </para>
/// <para>
/// This class points the cache at the build the provided assembly, the same way that WPF does when an assembly loads.
/// The key with the version is for the extensions that set <c>AssemblyVersion</c>.
/// </para>
/// <para>
/// The cache is internal to WPF. If the members are not found (for example, in a later version of .NET Framework), this
/// class does nothing.
/// </para>
/// </remarks>
static class WpfResourceAssemblies
{
    const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    /// <summary>
    /// Makes the pack URIs that have the name of the <paramref name="assembly"/> use this assembly. Call it on the UI thread.
    /// </summary>
    /// <returns><c>true</c> if the cache was changed, or <c>false</c> if the WPF members were not found.</returns>
    public static bool Use(Assembly assembly)
    {
        var cache = typeof(Application).Assembly
            .GetType("MS.Internal.AppModel.ResourceContainer")
            ?.GetField("_registeredResourceManagers", Members)
            ?.GetValue(null) as IDictionary;
        var wrapperType = typeof(UIElement).Assembly.GetType("MS.Internal.Resources.ResourceManagerWrapper");
        var assemblyProperty = wrapperType?.GetProperty("Assembly", Members);
        if (cache is null || wrapperType is null || assemblyProperty is null)
            return false;

        // The same keys that WPF makes: the name, then the name and the version (the URIs have no public key token,
        // because the extensions are not signed)
        var name = assembly.GetName();
        var nameKey = name.Name.ToLowerInvariant();
        foreach (var key in new[] { nameKey, nameKey + name.Version })
        {
            if (cache[key] is { } wrapper)
                assemblyProperty.SetValue(wrapper, assembly);
            else
                cache[key] = Activator.CreateInstance(wrapperType, Members, null, [assembly], null);
        }

        return true;
    }
}
