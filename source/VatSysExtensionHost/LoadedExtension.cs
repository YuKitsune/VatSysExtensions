using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Logging;

namespace VatSysExtensionHost;

public enum ExtensionState
{
    Stopped,
    Starting,
    Running,
    Stopping,

    /// <summary>
    /// The last start failed. The extension host stopped the extension, so that the stop can undo the part of the start that
    /// was done.
    /// </summary>
    Failed
}

/// <summary>
/// An extension that the extension host loaded. <see cref="ExtensionLoader"/> starts and stops it.
/// </summary>
/// <remarks>
/// Each extension merges its own copy of VatSysExtensions. In .NET, the identity of a type includes the assembly that contains
/// it, thus the extension host cannot cast to the types of the extension. This class calls the
/// <c>VatSysExtensions.Hosting.ExtensionRunner</c> of the extension with reflection. The runner uses only .NET Framework
/// types (<see cref="Task"/>, <see cref="CancellationToken"/>, <see cref="Type"/>, <see cref="Action"/>), and vatSys
/// loads these one time for all the extensions.
/// </remarks>
sealed class LoadedExtension
{
    // Do not change these names. They are the contract with all the copies of VatSysExtensions.
    public const string AttributeTypeName = "VatSysExtensions.Hosting.ExtensionAttribute";
    public const string InterfaceTypeName = "VatSysExtensions.Hosting.IExtension";
    const string RunnerTypeName = "VatSysExtensions.Hosting.ExtensionRunner";
    const string StartMethodName = "StartAsync";
    const string StopMethodName = "StopAsync";

    readonly object _runner;
    readonly MethodInfo _startMethod;
    readonly MethodInfo _stopMethod;

    /// <param name="extensionType">The class that has the attribute.</param>
    /// <param name="id">The ID from the attribute.</param>
    /// <param name="name">The name from the attribute, or <c>null</c> if the attribute has no name.</param>
    /// <param name="developer">The developer from the attribute, or <c>null</c> if the attribute has no developer.</param>
    /// <param name="assemblyPath">The full path of the extension assembly.</param>
    /// <param name="version">The version of the extension, or <c>null</c> if it is not known.</param>
    /// <exception cref="InvalidOperationException">The class does not implement the interface, or the runner is not found.</exception>
    public LoadedExtension(Type extensionType, string id, string? name, string? developer, string assemblyPath, string? version)
    {
        Id = id;
        Name = string.IsNullOrWhiteSpace(name) ? id : name!;
        Developer = developer;
        TypeName = extensionType.FullName;
        AssemblyPath = assemblyPath;
        Version = version;

        var extensionInterface = extensionType.GetInterfaces().FirstOrDefault(i => i.FullName == InterfaceTypeName)
            ?? throw new InvalidOperationException(
                $"The class {extensionType.FullName} has the attribute {AttributeTypeName}, but it does not implement {InterfaceTypeName}");

        // The runner is in the same assembly as the interface. This is the extension assembly if the extension merges
        // VatSysExtensions, or VatSysExtensions.dll if it does not.
        var runnerType = extensionInterface.Assembly.GetType(RunnerTypeName)
            ?? throw new InvalidOperationException($"Cannot find {RunnerTypeName} in {extensionInterface.Assembly.FullName}");

        Action<int, string, string, Exception?> log = (level, category, message, exception) =>
            Log.Add((LogLevel)level, category, message, exception);

        _runner = Invoke(() => Activator.CreateInstance(runnerType, extensionType, id, assemblyPath, log));
        _startMethod = GetMethod(runnerType, StartMethodName);
        _stopMethod = GetMethod(runnerType, StopMethodName);
    }

    /// <summary>
    /// The ID from the attribute. Only one extension with the same ID can run at a time.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// The name from the attribute, or the ID if the attribute has no name.
    /// </summary>
    public string Name { get; }

    public string? Developer { get; }

    /// <summary>
    /// The full name of the class that has the attribute. A reload finds the same class in the new build with it.
    /// </summary>
    public string TypeName { get; }

    public string AssemblyPath { get; }

    public string? Version { get; }

    public ExtensionLog Log { get; } = new();

    /// <summary>
    /// Only <see cref="ExtensionLoader"/> changes the state, on the UI thread.
    /// </summary>
    public ExtensionState State { get; set; } = ExtensionState.Stopped;

    /// <summary>
    /// <c>true</c> if the extension runs, starts, or stops.
    /// </summary>
    public bool IsActive => State is ExtensionState.Starting or ExtensionState.Running or ExtensionState.Stopping;

    public Task StartAsync(CancellationToken cancellationToken) =>
        Invoke(() => (Task)_startMethod.Invoke(_runner, [cancellationToken]));

    public Task StopAsync(CancellationToken cancellationToken) =>
        Invoke(() => (Task)_stopMethod.Invoke(_runner, [cancellationToken]));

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
