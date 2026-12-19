using System.IO;
using Microsoft.Extensions.Logging;
using VatSysExtensions.Core;
using VatSysExtensions.Core.Configuration;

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
/// need a lock. Only <see cref="Extensions"/> can be read on other threads.
/// </para>
/// </remarks>
sealed class ExtensionLoader(
    IErrorWindow errorWindow,
    ExtensionPackageCache packageCache,
    ProfileManifestLoader profileManifestLoader)
{
    const string LogCategory = "ExtensionHost";

    static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(30);
    static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(30);

    // Each change makes a new array, thus the vatSys threads can read it without a lock
    LoadedExtension[] _extensions = [];

    // The manifest of the profile, or null if the profile has none
    ProfileManifest? _profileManifest;

    /// <summary>
    /// The loaded extensions, in the sequence that they were loaded. You can get this property from all threads (for
    /// example, for the vatSys plugin calls). Changes after you get it do not change the list.
    /// </summary>
    public IReadOnlyList<LoadedExtension> Extensions => Volatile.Read(ref _extensions);

    /// <summary>
    /// Occurs on the UI thread when an extension is loaded or unloaded, or when the state of an extension changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Loads the extensions in <c>&lt;profile&gt;\Plugins</c> and <c>&lt;vatSys directory&gt;\bin\Plugins</c>, and
    /// starts the versions that the profile allows, in the sequence of their dependencies. Call this method one time,
    /// after vatSys loads the profile.
    /// </summary>
    /// <remarks>
    /// <para>The loader does these steps:</para>
    /// <list type="number">
    /// <item>It reads the manifest of the profile.</item>
    /// <item>It reads the manifests of all the installed extensions. It does not load an assembly.</item>
    /// <item>
    /// It adds all the extensions to <see cref="Extensions"/>, and finds the start order and the problems (see
    /// <see cref="ExtensionResolver"/>). The extensions that have a problem stay in the list, but cannot start.
    /// </item>
    /// <item>It starts the extensions in the start order.</item>
    /// </list>
    /// <para>The loader shows the problems in the vatSys error window.</para>
    /// </remarks>
    public async Task LoadInstalledExtensions()
    {
        var profileDirectory = ProfileDirectoryResolver.TryGetProfileDirectory(out var directory) ? directory.FullName : null;
        _profileManifest = await LoadProfileManifest(profileDirectory);

        // The profile directories first, so that for two copies of the same version, the copy in the profile starts
        var extensions = ReadExtensions(ExtensionLocations.GetSearchDirectories(profileDirectory));
        packageCache.RemoveUnused();

        SetExtensions([.._extensions, ..extensions]);
        var resolution = Resolve();
        foreach (var profileError in resolution.ProfileErrors)
        {
            errorWindow.Show(profileError);
        }

        foreach (var extension in resolution.StartOrder)
        {
            if (CanStart(extension))
            {
                await StartWithDependencies(extension, []);
            }
        }
    }

    // Without a manifest, the profile allows all the extensions
    async Task<ProfileManifest?> LoadProfileManifest(string? profileDirectory)
    {
        if (profileDirectory is null)
            return null;

        try
        {
            var result = await profileManifestLoader.LoadAsync(profileDirectory);
            foreach (var warning in result.Warnings)
            {
                errorWindow.Show(warning);
            }

            return result.Manifest;
        }
        catch (Exception ex)
        {
            errorWindow.Show($"Cannot read the extension manifest of the profile. All the extensions are allowed. {ex.Message}");
            return null;
        }
    }

    // Reads the manifests of the extensions in the directories. If a manifest cannot be read, the loader shows the error
    // and reads the other manifests.
    List<LoadedExtension> ReadExtensions(IEnumerable<string> directories)
    {
        var extensions = new List<LoadedExtension>();
        foreach (var sourcePath in directories.SelectMany(ExtensionLocations.FindExtensions))
        {
            try
            {
                extensions.Add(LoadExtension(sourcePath));
            }
            catch (Exception ex)
            {
                errorWindow.Show($"Cannot load the extension {sourcePath}: {ex.Message}");
            }
        }

        return extensions;
    }

    // Finds the problems of all the loaded extensions again. The loader shows only the problems that changed.
    Resolution Resolve()
    {
        var resolution = ExtensionResolver.Resolve(_extensions, _profileManifest);
        foreach (var extension in _extensions)
        {
            var problem = resolution.Problems.TryGetValue(extension, out var p) ? p : null;
            if (problem == extension.Problem)
                continue;

            extension.Problem = problem;
            if (problem is not null)
            {
                extension.Log.Add(LogLevel.Error, LogCategory, $"Cannot start: {problem}");
                errorWindow.Show($"Cannot start the extension {extension.Name}: {problem}");
            }
        }

        RaiseChanged();
        return resolution;
    }

    /// <summary>
    /// Loads the extension, and finds the problems of all the extensions again. The extension does not start.
    /// </summary>
    /// <param name="sourcePath">The path of a <c>.vsext</c> file.</param>
    /// <exception cref="InvalidDataException">The file is not a <c>.vsext</c> file, or the package is not valid.</exception>
    public LoadedExtension Load(string sourcePath)
    {
        var extension = LoadExtension(sourcePath);
        SetExtensions([.._extensions, extension]);
        Resolve();
        return extension;
    }

    /// <summary>
    /// Disables the extension and the extensions that depend on it, removes the extension from the list, and finds the
    /// problems of the other extensions again. The assembly stays in memory until vatSys closes.
    /// </summary>
    /// <exception cref="InvalidOperationException">The extension starts or stops.</exception>
    public async Task Unload(LoadedExtension extension)
    {
        if (extension.State is ExtensionState.Starting or ExtensionState.Stopping)
            throw new InvalidOperationException($"Cannot unload {extension.Name} while it starts or stops");

        await Stop(extension);

        SetExtensions(_extensions.Where(e => e != extension).ToArray());
        Resolve();
    }

    /// <summary>
    /// Reads the source of the extension again, and puts the new build in the place of the old build. If the old build
    /// runs, the loader stops it and the extensions that depend on it. Then it starts the new build and those extensions
    /// again. If the new build has a problem, it does not start (see <see cref="LoadedExtension.Problem"/>).
    /// </summary>
    /// <returns>The new build of the extension.</returns>
    /// <exception cref="InvalidOperationException">The extension starts or stops, or the new build has a different ID.</exception>
    /// <exception cref="InvalidDataException">The package of the new build is not valid.</exception>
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
        {
            await Stop(extension);
        }

        SetExtensions(_extensions.Select(e => e == extension ? newExtension : e).ToArray());
        Resolve();

        if (!wasRunning || !CanStart(newExtension))
        {
            return newExtension;
        }

        await Start(newExtension);

        // Start the dependents in the opposite sequence of the stop, thus each one after its dependencies
        foreach (var dependent in Enumerable.Reverse(dependents))
        {
            if (CanStart(dependent))
            {
                await Start(dependent);
            }
        }

        return newExtension;
    }

    // Reads the extension, but does not add it to the list, and does not load its assembly
    LoadedExtension LoadExtension(string sourcePath)
    {
        if (!string.Equals(Path.GetExtension(sourcePath), ExtensionPackageCache.PackageExtension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{sourcePath} is not a {ExtensionPackageCache.PackageExtension} package");

        var manifestPath = packageCache.Extract(sourcePath);
        var extension = new LoadedExtension(ExtensionManifest.Read(manifestPath), sourcePath);
        extension.Log.Add(LogLevel.Information, LogCategory, $"Loaded {extension.Name} {extension.Version} from {sourcePath}");
        return extension;
    }

    /// <summary>
    /// <c>true</c> if the extension is stopped or failed, it has no problem, and no other extension with the same ID is active.
    /// </summary>
    public bool CanStart(LoadedExtension extension)
    {
        return extension.State is ExtensionState.Stopped or ExtensionState.Failed &&
            extension.Problem is null &&
            !HasActiveExtensionWithSameId(extension);
    }

    /// <summary>
    /// <c>true</c> if another extension with the same ID runs, starts, or stops.
    /// </summary>
    public bool HasActiveExtensionWithSameId(LoadedExtension extension)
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
    /// starts the latest version in the range that the extension needs. If the extension fails to start, the loader
    /// stops it, so that <c>StopAsync</c> undoes the part of <c>StartAsync</c> that ran. Then the state is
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
            throw new InvalidOperationException(extension.Problem is not null
                ? $"Cannot start {extension.Name}: {extension.Problem}"
                : $"Cannot start {extension.Name}. It already runs, or another extension with the same ID is active.");
        }

        if (!starting.Add(extension))
            throw new InvalidOperationException($"Cannot start {extension.Name}. It is in a dependency cycle.");

        foreach (var dependency in extension.Manifest.Dependencies)
        {
            var range = dependency.Value;
            if (_extensions.Any(e =>
                    e.Id == dependency.Key &&
                    e.State == ExtensionState.Running &&
                    range.Satisfies(e.Version)))
                continue;

            var available = _extensions
                .Where(e =>
                    e.Id == dependency.Key &&
                    range.Satisfies(e.Version) &&
                    CanStart(e))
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
    /// Stops the extensions that depend on the extension, and then the extension. If the extension does not run, this
    /// method does nothing.
    /// </summary>
    public async Task Stop(LoadedExtension extension)
    {
        if (extension.State != ExtensionState.Running)
            return;

        foreach (var dependent in GetRunningDependents(extension))
        {
            await StopExtension(dependent);
        }

        await StopExtension(extension);
    }

    /// <summary>
    /// Stops all the extensions that run. Each extension stops after the extensions that depend on it. This method does
    /// not wait for the extensions to stop, because vatSys closes after it.
    /// </summary>
    public void StopAll()
    {
        var stopped = new HashSet<LoadedExtension>();
        foreach (var extension in _extensions.Where(e => e.State == ExtensionState.Running))
        {
            foreach (var toStop in GetRunningDependents(extension).Append(extension))
            {
                if (!stopped.Add(toStop))
                    continue;

                try
                {
                    _ = toStop.StopAsync(CancellationToken.None);
                }
                catch (Exception ex)
                {
                    errorWindow.Show($"Cannot stop the extension {toStop.Name}: {ex.Message}");
                }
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

    void SetExtensions(LoadedExtension[] extensions) => Volatile.Write(ref _extensions, extensions);

    void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
