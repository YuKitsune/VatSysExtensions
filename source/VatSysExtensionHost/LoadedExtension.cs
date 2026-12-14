using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Logging;
using NuGet.Versioning;

namespace VatSysExtensionHost;

public enum ExtensionState
{
    Stopped,
    Starting,
    Running,
    Stopping,

    /// <summary>
    /// The extension cannot start (for example, the last start failed, or a dependency is missing). See
    /// <see cref="LoadedExtension.Problem"/>.
    /// </summary>
    Failed
}

/// <summary>
/// An extension that the extension host knows. <see cref="ExtensionLoader"/> starts and stops it.
/// </summary>
/// <remarks>
/// <para>
/// The extension host reads the manifests of all the extensions, and checks them, before it loads an assembly. Thus,
/// this class loads the assembly of the extension at the first start.
/// </para>
/// <para>
/// Each extension merges its own copy of VatSysExtensions. In .NET, the identity of a type includes the assembly that
/// contains it, thus the extension host cannot cast to the types of the extension. This class calls the
/// <c>VatSysExtensions.Hosting.ExtensionRunner</c> of the extension with reflection. The runner uses only .NET Framework
/// types (<see cref="Task"/>, <see cref="CancellationToken"/>, <see cref="Type"/>, <see cref="Action"/>), and vatSys
/// loads these one time for all the extensions.
/// </para>
/// </remarks>
/// <param name="manifest">The manifest of the extension.</param>
/// <param name="sourcePath">The <c>.vsext</c> file or the <c>extension.json</c> file that the extension came from.</param>
sealed class LoadedExtension(ExtensionManifest manifest, string sourcePath)
{
    // Do not change these names. They are the contract with all the copies of VatSysExtensions.
    const string InterfaceTypeName = "VatSysExtensions.Hosting.IExtension";
    const string RunnerTypeName = "VatSysExtensions.Hosting.ExtensionRunner";
    const string StartMethodName = "StartAsync";
    const string StopMethodName = "StopAsync";

    Assembly? _assembly;
    object? _runner;
    MethodInfo? _startMethod;
    MethodInfo? _stopMethod;

    public ExtensionManifest Manifest { get; } = manifest;

    /// <summary>
    /// The <c>.vsext</c> file or the <c>extension.json</c> file that the extension came from. A reload reads it again.
    /// </summary>
    public string SourcePath { get; } = sourcePath;

    /// <summary>
    /// The ID from the manifest. Only one extension with the same ID can run at a time.
    /// </summary>
    public string Id => Manifest.Id;

    public string Name => Manifest.Name;

    public string? Developer => Manifest.Developer;

    public NuGetVersion Version => Manifest.Version;

    public ExtensionLog Log { get; } = new();

    /// <summary>
    /// Only <see cref="ExtensionLoader"/> changes the state, on the UI thread.
    /// </summary>
    public ExtensionState State { get; set; } = ExtensionState.Stopped;

    /// <summary>
    /// Why the profile does not allow the extension, or <c>null</c> if the profile allows it. The extension cannot
    /// start while it has a reason.
    /// </summary>
    public string? DisallowedReason { get; set; }

    /// <summary>
    /// Why the extension cannot start, or <c>null</c> if there is no problem.
    /// </summary>
    public string? Problem { get; set; }

    /// <summary>
    /// <c>true</c> if the extension runs, starts, or stops.
    /// </summary>
    public bool IsActive => State is ExtensionState.Starting or ExtensionState.Running or ExtensionState.Stopping;

    /// <summary>
    /// Loads the assembly of the extension if it is not loaded, and starts the extension.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The entry assembly does not have exactly one extension class, or the runner is not found.
    /// </exception>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_runner is null)
            LoadAssembly();

        // Another build of the extension can be the last that loaded. Make the views of this build use its own XAML.
        if (!WpfResourceAssemblies.Use(_assembly!))
            Log.Add(LogLevel.Warning, "ExtensionHost", "Cannot select the XAML resources of this build. The views can use the resources of another build.");

        return Invoke(() => (Task)_startMethod!.Invoke(_runner, [cancellationToken]));
    }

    /// <summary>
    /// Stops the extension. If the assembly is not loaded, the extension did not start, and this method does nothing.
    /// </summary>
    public Task StopAsync(CancellationToken cancellationToken) =>
        _runner is null
            ? Task.CompletedTask
            : Invoke(() => (Task)_stopMethod!.Invoke(_runner, [cancellationToken]));

    void LoadAssembly()
    {
        var assembly = new ExtensionLoadContext(Manifest.EntryAssemblyPath).LoadMainAssembly();

        // Compare the full name of the interface, because the interface is a different type in each copy of
        // VatSysExtensions
        var extensionTypes = assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract)
            .Where(t => t.GetInterfaces().Any(i => i.FullName == InterfaceTypeName))
            .ToList();

        if (extensionTypes.Count != 1)
        {
            var found = extensionTypes.Count == 0
                ? "has no class"
                : $"has {extensionTypes.Count} classes ({string.Join(", ", extensionTypes.Select(t => t.FullName))})";
            throw new InvalidOperationException(
                $"{Manifest.EntryAssemblyPath} {found} that implements {InterfaceTypeName}. It must have exactly one.");
        }

        var extensionType = extensionTypes[0];
        var extensionInterface = extensionType.GetInterfaces().First(i => i.FullName == InterfaceTypeName);

        // The runner is in the same assembly as the interface. This is the extension assembly if the extension merges
        // VatSysExtensions.Hosting, or VatSysExtensions.Hosting.dll if it does not.
        var runnerType = extensionInterface.Assembly.GetType(RunnerTypeName)
            ?? throw new InvalidOperationException($"Cannot find {RunnerTypeName} in {extensionInterface.Assembly.FullName}");

        Action<int, string, string, Exception?> log = (level, category, message, exception) =>
            Log.Add((LogLevel)level, category, message, exception);

        var startMethod = GetMethod(runnerType, StartMethodName);
        var stopMethod = GetMethod(runnerType, StopMethodName);
        _runner = Invoke(() => Activator.CreateInstance(runnerType, extensionType, Id, Manifest.EntryAssemblyPath, log));
        _assembly = assembly;
        _startMethod = startMethod;
        _stopMethod = stopMethod;
    }

    static MethodInfo GetMethod(Type runnerType, string methodName)
    {
        var method = runnerType.GetMethod(methodName, [typeof(CancellationToken)]);
        if (method is null || method.ReturnType != typeof(Task))
        {
            throw new InvalidOperationException(
                $"The class {runnerType.AssemblyQualifiedName} does not have the method Task {methodName}(CancellationToken)");
        }

        return method;
    }

    static T Invoke<T>(Func<T> invoke)
    {
        try
        {
            return invoke();
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            // Show the exception from the extension, and not the exception from reflection
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }
}
