using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Extensions.Logging;
using VatSysExtensions;

namespace VatSysExtensionHost;

/// <summary>
/// Loads the extensions, and starts and stops them.
/// </summary>
/// <remarks>
/// <para>
/// The loader can load many builds of an extension with the same ID (for example, to compare a change with the old build),
/// but only one of them can run at a time.
/// </para>
/// <para>
/// Call all the methods on the vatSys UI thread. The extensions start and stop on the UI thread, and the state does not
/// need a lock.
/// </para>
/// </remarks>
sealed class ExtensionLoader(IErrorWindow errorWindow)
{
    // The file beside the extension assembly that contains the version of the extension
    const string VersionFileName = "version.txt";

    // The category of the log entries that the loader writes to the log of an extension
    const string LogCategory = "ExtensionHost";

    static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(30);
    static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(30);

    readonly List<LoadedExtension> _extensions = new();

    /// <summary>
    /// The loaded extensions, in the sequence that they were loaded.
    /// </summary>
    public IReadOnlyList<LoadedExtension> Extensions => _extensions;

    /// <summary>
    /// Occurs on the UI thread when an extension is loaded or unloaded, or when the state of an extension changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Loads the extensions in the assembly. The extensions do not start.
    /// </summary>
    /// <param name="assemblyPath">The full path of the extension assembly.</param>
    /// <returns>An extension for each class in the assembly that has the attribute.</returns>
    public IReadOnlyList<LoadedExtension> Load(string assemblyPath)
    {
        var extensions = LoadAssembly(assemblyPath);
        _extensions.AddRange(extensions);
        RaiseChanged();
        return extensions;
    }

    /// <summary>
    /// Disables the extension if it runs, and removes it from the list. The assembly stays in memory until vatSys closes.
    /// </summary>
    /// <exception cref="InvalidOperationException">The extension starts or stops.</exception>
    public async Task Unload(LoadedExtension extension)
    {
        if (extension.State is ExtensionState.Starting or ExtensionState.Stopping)
            throw new InvalidOperationException($"Cannot unload {extension.Name} while it starts or stops");

        if (extension.State == ExtensionState.Running)
            await StopExtension(extension);

        _extensions.Remove(extension);
        RaiseChanged();
    }

    /// <summary>
    /// Loads the assembly of the extension again, and puts the new build in the place of the old build. If the old build
    /// runs, the loader stops it, and then starts the new build.
    /// </summary>
    /// <returns>The new build of the extension.</returns>
    /// <exception cref="InvalidOperationException">
    /// The extension starts or stops, or the new build does not have the class of the extension.
    /// </exception>
    public async Task<LoadedExtension> Reload(LoadedExtension extension)
    {
        if (extension.State is ExtensionState.Starting or ExtensionState.Stopping)
            throw new InvalidOperationException($"Cannot reload {extension.Name} while it starts or stops");

        // Load the new build first. If it cannot load, the old build continues to run.
        var newExtension = LoadAssembly(extension.AssemblyPath).FirstOrDefault(p => p.TypeName == extension.TypeName)
            ?? throw new InvalidOperationException($"{extension.AssemblyPath} does not have the class {extension.TypeName}");

        var wasRunning = extension.State == ExtensionState.Running;
        if (wasRunning)
            await StopExtension(extension);

        _extensions[_extensions.IndexOf(extension)] = newExtension;
        RaiseChanged();

        if (wasRunning)
            await Start(newExtension);

        return newExtension;
    }

    // Loads the extensions in the assembly, but does not add them to the list
    List<LoadedExtension> LoadAssembly(string assemblyPath)
    {
        var assembly = new ExtensionLoadContext(assemblyPath).LoadMainAssembly();
        var version = ReadVersion(assemblyPath);

        var extensions = new List<LoadedExtension>();
        foreach (var type in assembly.GetTypes())
        {
            // Use CustomAttributeData, and not GetCustomAttribute<T>, because the attribute is a different type in
            // each copy of VatSysExtensions
            var attribute = type.GetCustomAttributesData()
                .FirstOrDefault(a => a.AttributeType.FullName == LoadedExtension.AttributeTypeName);
            if (attribute is null)
                continue;

            var id = (string)attribute.ConstructorArguments[0].Value;
            var name = GetNamedArgument(attribute, "Name");
            var developer = GetNamedArgument(attribute, "Developer");
            var extension = new LoadedExtension(type, id, name, developer, assemblyPath, version);
            extension.Log.Add(LogLevel.Information, LogCategory, $"Loaded {type.FullName} from {assemblyPath}");
            extensions.Add(extension);
        }

        if (extensions.Count == 0)
            throw new InvalidOperationException($"{assemblyPath} has no class with the attribute {LoadedExtension.AttributeTypeName}");

        return extensions;
    }

    /// <summary>
    /// <c>true</c> if the extension is stopped or failed, and no other extension with the same ID runs.
    /// </summary>
    public bool CanStart(LoadedExtension extension)
    {
        return extension.State is ExtensionState.Stopped or ExtensionState.Failed && !IsAnotherBuildActive(extension);
    }

    /// <summary>
    /// <c>true</c> if another extension with the same ID runs, starts, or stops.
    /// </summary>
    public bool IsAnotherBuildActive(LoadedExtension extension)
    {
        return _extensions.Any(p => p != extension && p.Id == extension.Id && p.IsActive);
    }

    /// <summary>
    /// Starts the extension. If the start fails, the loader stops the extension, so that the stop can undo the part of the
    /// start that was done. Then the state is <see cref="ExtensionState.Failed"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The extension cannot start. See <see cref="CanStart"/>.</exception>
    public async Task Start(LoadedExtension extension)
    {
        if (!CanStart(extension))
            throw new InvalidOperationException($"Cannot start {extension.Name}. It already runs, or another build of it runs.");

        SetState(extension, ExtensionState.Starting);
        try
        {
            using var timeout = new CancellationTokenSource(StartTimeout);
            await extension.StartAsync(timeout.Token);
            extension.Log.Add(LogLevel.Information, LogCategory, "Started");
            SetState(extension, ExtensionState.Running);
        }
        catch (Exception ex)
        {
            extension.Log.Add(LogLevel.Error, LogCategory, "Cannot start", ex);
            errorWindow.Show($"Cannot start the extension {extension.Name}: {ex.Message}");
            await StopExtension(extension);
            SetState(extension, ExtensionState.Failed);
        }
    }

    /// <summary>
    /// Stops the extension. If the extension does not run, this method does nothing.
    /// </summary>
    public async Task Stop(LoadedExtension extension)
    {
        if (extension.State != ExtensionState.Running)
            return;

        await StopExtension(extension);
    }

    /// <summary>
    /// Stops all the extensions that run. This method does not wait for the extensions to stop, because vatSys closes after
    /// it.
    /// </summary>
    public void StopAll()
    {
        foreach (var extension in _extensions.Where(p => p.State == ExtensionState.Running))
        {
            try
            {
                _ = extension.StopAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                errorWindow.Show($"Cannot stop the extension {extension.Name}: {ex.Message}");
            }
        }
    }

    async Task StopExtension(LoadedExtension extension)
    {
        SetState(extension, ExtensionState.Stopping);
        try
        {
            using var timeout = new CancellationTokenSource(StopTimeout);
            await extension.StopAsync(timeout.Token);
            extension.Log.Add(LogLevel.Information, LogCategory, "Stopped");
        }
        catch (Exception ex)
        {
            extension.Log.Add(LogLevel.Error, LogCategory, "Cannot stop", ex);
            errorWindow.Show($"Cannot stop the extension {extension.Name}: {ex.Message}");
        }
        finally
        {
            SetState(extension, ExtensionState.Stopped);
        }
    }

    void SetState(LoadedExtension extension, ExtensionState state)
    {
        extension.State = state;
        RaiseChanged();
    }

    void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    static string? GetNamedArgument(CustomAttributeData attribute, string name)
    {
        return attribute.NamedArguments
            .Where(a => a.MemberName == name)
            .Select(a => a.TypedValue.Value as string)
            .FirstOrDefault();
    }

    // The version is the text in version.txt beside the assembly, or the file version of the assembly
    static string? ReadVersion(string assemblyPath)
    {
        var versionFilePath = Path.Combine(Path.GetDirectoryName(assemblyPath), VersionFileName);
        if (File.Exists(versionFilePath))
        {
            var version = File.ReadAllText(versionFilePath).Trim();
            if (version.Length > 0)
                return version;
        }

        var fileVersion = FileVersionInfo.GetVersionInfo(assemblyPath).FileVersion;
        return string.IsNullOrWhiteSpace(fileVersion) ? null : fileVersion;
    }
}
