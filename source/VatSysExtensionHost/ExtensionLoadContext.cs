using System.IO;
using System.Reflection;

namespace VatSysExtensionHost;

/// <summary>
/// Loads an extension assembly and its dependencies. Each load of an extension file makes a new context, thus the extension host
/// can load two builds of the same extension.
/// </summary>
/// <remarks>
/// <para>
/// .NET Framework cannot unload an assembly from the AppDomain. Thus, the context reads each assembly into memory and
/// loads it from the bytes. The files stay unlocked, so that a new build can replace them. The assemblies stay in
/// memory until vatSys closes.
/// </para>
/// <para>
/// When an assembly of this context needs a dependency, the context uses the first of these:
/// </para>
/// <list type="number">
/// <item>An assembly that this context already loaded.</item>
/// <item>
/// An assembly with the same full name that vatSys or a normal plugin loaded from a file (for example, Harmony). Thus,
/// all the extensions use one copy of a shared assembly.
/// </item>
/// <item>The file with the same name in the directory of the extension assembly.</item>
/// </list>
/// </remarks>
sealed class ExtensionLoadContext
{
    readonly string _assemblyPath;
    readonly string _directory;
    readonly List<Assembly> _assemblies = new();
    readonly object _gate = new();

    /// <param name="assemblyPath">The full path of the extension assembly.</param>
    public ExtensionLoadContext(string assemblyPath)
    {
        _assemblyPath = assemblyPath;
        _directory = Path.GetDirectoryName(assemblyPath);
        AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
    }

    /// <summary>
    /// Loads the extension assembly.
    /// </summary>
    public Assembly LoadMainAssembly()
    {
        lock (_gate)
        {
            return LoadFromFile(_assemblyPath);
        }
    }

    // The CLR calls this handler on any thread, when it cannot find a dependency in the vatSys directory. The CLR
    // calls the handlers of all the contexts until one of them gives an assembly.
    Assembly? OnAssemblyResolve(object sender, ResolveEventArgs args)
    {
        lock (_gate)
        {
            if (args.RequestingAssembly is null || !_assemblies.Contains(args.RequestingAssembly))
                return null;

            var alreadyLoaded = _assemblies.FirstOrDefault(a => a.FullName == args.Name);
            if (alreadyLoaded is not null)
                return alreadyLoaded;

            // An assembly that is loaded from bytes has no location. Thus, this does not find the assemblies of the
            // extensions.
            var shared = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location) && a.FullName == args.Name);
            if (shared is not null)
                return shared;

            var dependencyPath = Path.Combine(_directory, $"{new AssemblyName(args.Name).Name}.dll");
            return File.Exists(dependencyPath) ? LoadFromFile(dependencyPath) : null;
        }
    }

    Assembly LoadFromFile(string assemblyPath)
    {
        // Load the symbols too, so that the stack traces show the line numbers
        var symbolsPath = Path.ChangeExtension(assemblyPath, ".pdb");
        var assembly = File.Exists(symbolsPath)
            ? Assembly.Load(File.ReadAllBytes(assemblyPath), File.ReadAllBytes(symbolsPath))
            : Assembly.Load(File.ReadAllBytes(assemblyPath));

        _assemblies.Add(assembly);
        return assembly;
    }
}
