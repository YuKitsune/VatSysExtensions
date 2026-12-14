using System.IO;
using Microsoft.Extensions.Logging;
using VatSysExtensions;
using VatSysExtensions.Configuration;

namespace VatSysExtensionHost;

/// <summary>
/// Loads the extensions, and starts and stops them.
/// </summary>
/// <remarks>
/// <para>
/// The loader can load many builds of an extension with the same ID (for example, two versions, or a change and the old
/// build), but only one of them can run at a time.
/// </para>
/// <para>
/// An extension starts after the extensions that it depends on, and stops before them.
/// </para>
/// <para>
/// Call all the methods on the vatSys UI thread. The extensions start and stop on the UI thread, and the state does not
/// need a lock.
/// </para>
/// </remarks>
sealed class ExtensionLoader(
    IErrorWindow errorWindow,
    ExtensionPackageCache packageCache,
    ProfileManifestLoader profileManifestLoader)
{
    // The category of the log entries that the loader writes to the log of an extension
    const string LogCategory = "ExtensionHost";

    static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(30);
    static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(30);

    readonly List<LoadedExtension> _extensions = new();

    // The extensions that run, in the sequence that they started. StopAll stops them in the opposite sequence.
    readonly List<LoadedExtension> _runningExtensions = new();

    // The manifest of the profile, or null if the profile has none
    ProfileManifest? _profileManifest;

    /// <summary>
    /// The loaded extensions, in the sequence that they were loaded.
    /// </summary>
    public IReadOnlyList<LoadedExtension> Extensions => _extensions;

    /// <summary>
    /// Occurs on the UI thread when an extension is loaded or unloaded, or when the state of an extension changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Loads the extensions in <c>&lt;profile&gt;\Extensions</c> and <c>&lt;vatSys directory&gt;\Extensions</c>, and
    /// starts the versions that the profile allows, in the sequence of their dependencies. Call this method one time,
    /// after vatSys loads the profile.
    /// </summary>
    /// <remarks>
    /// The loader reads all the manifests and checks them before it loads an assembly. It shows the problems in the vatSys
    /// error window, and starts the extensions that have no problem.
    /// </remarks>
    public async Task LoadInstalledExtensions()
    {
        var profileDirectory = ProfileDirectoryResolver.TryGetProfileDirectory(out var directory) ? directory.FullName : null;
        await LoadProfileManifest(profileDirectory);

        // The profile directory first, so that for two copies of the same version, the copy in the profile starts
        var directories = new[]
        {
            profileDirectory is null ? null : ExtensionLocations.GetProfileDirectory(profileDirectory),
            ExtensionLocations.GlobalDirectory
        }.OfType<string>();
        foreach (var sourcePath in directories.SelectMany(ExtensionLocations.FindExtensions))
        {
            try
            {
                _extensions.Add(LoadExtension(sourcePath));
            }
            catch (Exception ex)
            {
                errorWindow.Show($"Cannot load the extension {sourcePath}: {ex.Message}");
            }
        }

        packageCache.RemoveUnused();

        var resolution = ExtensionResolver.Resolve(_extensions, _profileManifest);
        foreach (var disallowed in resolution.Disallowed)
            disallowed.Key.DisallowedReason = disallowed.Value;

        foreach (var problem in resolution.Problems)
        {
            problem.Key.Problem = problem.Value;
            problem.Key.State = ExtensionState.Failed;
            problem.Key.Log.Add(LogLevel.Error, LogCategory, $"Cannot start: {problem.Value}");
            errorWindow.Show($"Cannot start the extension {problem.Key.Name}: {problem.Value}");
        }

        foreach (var profileError in resolution.ProfileErrors)
            errorWindow.Show(profileError);

        RaiseChanged();

        foreach (var extension in resolution.StartOrder)
        {
            if (CanStart(extension))
                await StartWithDependencies(extension, []);
        }
    }

    async Task LoadProfileManifest(string? profileDirectory)
    {
        if (profileDirectory is null)
            return;

        try
        {
            var warnings = new List<string>();
            _profileManifest = await profileManifestLoader.LoadAsync(profileDirectory, warnings);
            foreach (var warning in warnings)
                errorWindow.Show(warning);
        }
        catch (Exception ex)
        {
            // Without the manifest, the profile allows all the extensions
            errorWindow.Show($"Cannot read the extension manifest of the profile. All the extensions are allowed. {ex.Message}");
        }
    }

    /// <summary>
    /// Loads the extension. The extension does not start.
    /// </summary>
    /// <param name="sourcePath">The path of a <c>.vsext</c> file, or of an <c>extension.json</c> file.</param>
    /// <exception cref="InvalidDataException">The package or the manifest is not valid.</exception>
    public LoadedExtension Load(string sourcePath)
    {
        var extension = LoadExtension(sourcePath);
        _extensions.Add(extension);
        RaiseChanged();
        return extension;
    }

    /// <summary>
    /// Disables the extension and the extensions that depend on it, and removes the extension from the list. The
    /// assembly stays in memory until vatSys closes.
    /// </summary>
    /// <exception cref="InvalidOperationException">The extension starts or stops.</exception>
    public async Task Unload(LoadedExtension extension)
    {
        if (extension.State is ExtensionState.Starting or ExtensionState.Stopping)
            throw new InvalidOperationException($"Cannot unload {extension.Name} while it starts or stops");

        await Stop(extension);

        _extensions.Remove(extension);
        RaiseChanged();
    }

    /// <summary>
    /// Reads the source of the extension again, and puts the new build in the place of the old build. If the old build
    /// runs, the loader stops it and the extensions that depend on it. Then it starts the new build and those extensions
    /// again.
    /// </summary>
    /// <returns>The new build of the extension.</returns>
    /// <exception cref="InvalidOperationException">The extension starts or stops, or the new build has a different ID.</exception>
    /// <exception cref="InvalidDataException">The package or the manifest of the new build is not valid.</exception>
    public async Task<LoadedExtension> Reload(LoadedExtension extension)
    {
        if (extension.State is ExtensionState.Starting or ExtensionState.Stopping)
            throw new InvalidOperationException($"Cannot reload {extension.Name} while it starts or stops");

        // Read the new build first. If it is not valid, the old build continues to run.
        var newExtension = LoadExtension(extension.SourcePath);
        if (newExtension.Id != extension.Id)
        {
            throw new InvalidOperationException(
                $"The ID of the new build is {newExtension.Id}, and not {extension.Id}. Add the new build as a different extension.");
        }

        var wasRunning = extension.State == ExtensionState.Running;
        var dependents = GetRunningDependents(extension);
        if (wasRunning)
            await Stop(extension);

        _extensions[_extensions.IndexOf(extension)] = newExtension;
        RaiseChanged();

        if (!wasRunning)
            return newExtension;

        await Start(newExtension);

        // Start the dependents in the opposite sequence of the stop, thus each one after its dependencies
        foreach (var dependent in Enumerable.Reverse(dependents))
        {
            if (CanStart(dependent))
                await Start(dependent);
        }

        return newExtension;
    }

    // Reads the extension, but does not add it to the list, and does not load its assembly
    LoadedExtension LoadExtension(string sourcePath)
    {
        var manifestPath = string.Equals(Path.GetExtension(sourcePath), ExtensionPackageCache.PackageExtension, StringComparison.OrdinalIgnoreCase)
            ? packageCache.Extract(sourcePath)
            : sourcePath;

        var manifest = ExtensionManifest.Read(manifestPath);
        var extension = new LoadedExtension(manifest, sourcePath)
        {
            DisallowedReason = ExtensionResolver.GetDisallowedReason(manifest, _profileManifest)
        };

        extension.Log.Add(LogLevel.Information, LogCategory, $"Loaded {extension.Name} {extension.Version} from {sourcePath}");
        if (extension.DisallowedReason is not null)
            extension.Log.Add(LogLevel.Warning, LogCategory, $"The profile does not allow this extension: {extension.DisallowedReason}");

        return extension;
    }

    /// <summary>
    /// <c>true</c> if the extension is stopped or failed, the profile allows it, and no other build of it runs.
    /// </summary>
    public bool CanStart(LoadedExtension extension)
    {
        return extension.State is ExtensionState.Stopped or ExtensionState.Failed &&
            extension.DisallowedReason is null &&
            !IsAnotherBuildActive(extension);
    }

    /// <summary>
    /// <c>true</c> if another extension with the same ID runs, starts, or stops.
    /// </summary>
    public bool IsAnotherBuildActive(LoadedExtension extension)
    {
        return _extensions.Any(p => p != extension && p.Id == extension.Id && p.IsActive);
    }

    /// <summary>
    /// Gets the extensions that run and depend on the extension, directly or through other extensions. Each extension in
    /// the list comes before the extensions that it depends on, thus the list is the sequence in which to stop them.
    /// </summary>
    public IReadOnlyList<LoadedExtension> GetRunningDependents(LoadedExtension extension)
    {
        var dependents = new List<LoadedExtension>();
        AddDependents(extension);
        return dependents;

        void AddDependents(LoadedExtension dependency)
        {
            // Only one build of an ID runs, thus the ID identifies the running dependency
            var directDependents = _extensions.Where(e =>
                e.State == ExtensionState.Running &&
                e.Manifest.Dependencies.ContainsKey(dependency.Id) &&
                !dependents.Contains(e));

            foreach (var dependent in directDependents.ToList())
            {
                AddDependents(dependent);
                if (!dependents.Contains(dependent))
                    dependents.Add(dependent);
            }
        }
    }

    /// <summary>
    /// Starts the dependencies of the extension that do not run, and then the extension. For each dependency, the loader
    /// starts the latest version in the range that the extension needs. If a start fails, the loader stops the
    /// extension, so that the stop can undo the part of the start that was done. Then the state is
    /// <see cref="ExtensionState.Failed"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The extension cannot start (see <see cref="CanStart"/>), or a dependency is not available.
    /// </exception>
    public Task Start(LoadedExtension extension) => StartWithDependencies(extension, []);

    async Task StartWithDependencies(LoadedExtension extension, HashSet<LoadedExtension> starting)
    {
        if (!CanStart(extension))
        {
            throw new InvalidOperationException(extension.DisallowedReason is not null
                ? $"Cannot start {extension.Name}. The profile does not allow it: {extension.DisallowedReason}"
                : $"Cannot start {extension.Name}. It already runs, or another build of it runs.");
        }

        if (!starting.Add(extension))
            throw new InvalidOperationException($"Cannot start {extension.Name}. It is in a dependency cycle.");

        foreach (var dependency in extension.Manifest.Dependencies)
        {
            var range = dependency.Value;
            if (_extensions.Any(e => e.Id == dependency.Key && e.State == ExtensionState.Running && range.Satisfies(e.Version)))
                continue;

            var available = _extensions
                .Where(e => e.Id == dependency.Key && range.Satisfies(e.Version) && CanStart(e))
                .OrderByDescending(e => e.Version)
                .FirstOrDefault()
                ?? throw new InvalidOperationException(
                    $"Cannot start {extension.Name}. It needs {dependency.Key} {range.ToNormalizedString()}, and no version in that range is installed and can start.");

            await StartWithDependencies(available, starting);
            if (available.State != ExtensionState.Running)
                throw new InvalidOperationException($"Cannot start {extension.Name}. Its dependency {available.Name} did not start.");
        }

        await StartExtension(extension);
    }

    async Task StartExtension(LoadedExtension extension)
    {
        SetState(extension, ExtensionState.Starting);
        try
        {
            using var timeout = new CancellationTokenSource(StartTimeout);
            await extension.StartAsync(timeout.Token);
            extension.Problem = null;
            extension.Log.Add(LogLevel.Information, LogCategory, "Started");
            SetState(extension, ExtensionState.Running);
        }
        catch (Exception ex)
        {
            extension.Log.Add(LogLevel.Error, LogCategory, "Cannot start", ex);
            errorWindow.Show($"Cannot start the extension {extension.Name}: {ex.Message}");
            await StopExtension(extension);
            extension.Problem = ex.Message;
            SetState(extension, ExtensionState.Failed);
        }
    }

    /// <summary>
    /// Stops the extensions that depend on the extension, and then the extension. If the extension does not run, this
    /// method does nothing.
    /// </summary>
    public async Task Stop(LoadedExtension extension)
    {
        if (extension.State != ExtensionState.Running)
            return;

        foreach (var dependent in GetRunningDependents(extension))
            await StopExtension(dependent);

        await StopExtension(extension);
    }

    /// <summary>
    /// Stops all the extensions that run, in the opposite sequence of their start. This method does not wait for the
    /// extensions to stop, because vatSys closes after it.
    /// </summary>
    public void StopAll()
    {
        foreach (var extension in Enumerable.Reverse(_runningExtensions).ToList())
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

        _runningExtensions.Remove(extension);
        if (state == ExtensionState.Running)
            _runningExtensions.Add(extension);

        RaiseChanged();
    }

    void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
