using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VatSysExtensions;

namespace VatSysExtensionHost.ViewModels;

/// <summary>
/// An extension in the list of the Extension Manager, and its details and controls.
/// </summary>
public partial class ExtensionItemViewModel : ObservableObject
{
    readonly ExtensionLoader _loader = null!;
    readonly IErrorWindow _errorWindow = null!;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    [NotifyPropertyChangedFor(nameof(EnableOrDisableText))]
    ExtensionState state;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EnableOrDisableCommand))]
    bool canEnableOrDisable;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnloadCommand))]
    [NotifyCanExecuteChangedFor(nameof(ReloadCommand))]
    bool canUnloadOrReload;

    // Tells the user why the extension cannot be enabled, or null if it can be enabled
    [ObservableProperty] string? enableBlockedReason;

    // Example data for the XAML designer. Do not use at runtime.
    public ExtensionItemViewModel(string name, string developer, string id, string version, string assemblyPath, ExtensionState state)
    {
        Name = name;
        Developer = developer;
        Id = id;
        Version = version;
        AssemblyPath = assemblyPath;
        State = state;
    }

    internal ExtensionItemViewModel(LoadedExtension extension, ExtensionLoader loader, IErrorWindow errorWindow)
    {
        Extension = extension;
        _loader = loader;
        _errorWindow = errorWindow;

        Name = extension.Name;
        Developer = extension.Developer ?? "Unknown";
        Id = extension.Id;
        Version = extension.Version ?? "Unknown";
        AssemblyPath = extension.AssemblyPath;
        Refresh();
    }

    internal LoadedExtension Extension { get; } = null!;

    public string Name { get; }

    public string Developer { get; }

    public string Id { get; }

    public string Version { get; }

    public string AssemblyPath { get; }

    public string StateText => State switch
    {
        ExtensionState.Stopped => "Disabled",
        ExtensionState.Starting => "Enabling...",
        ExtensionState.Running => "Enabled",
        ExtensionState.Stopping => "Disabling...",
        ExtensionState.Failed => "Failed",
        _ => State.ToString()
    };

    public string EnableOrDisableText => State is ExtensionState.Running or ExtensionState.Stopping ? "Disable" : "Enable";

    /// <summary>
    /// Gets the state from the extension. The state of the other extensions with the same ID also changes
    /// <see cref="CanEnableOrDisable"/>.
    /// </summary>
    public void Refresh()
    {
        State = Extension.State;
        CanEnableOrDisable = State == ExtensionState.Running || _loader.CanStart(Extension);
        CanUnloadOrReload = State is ExtensionState.Stopped or ExtensionState.Running or ExtensionState.Failed;
        EnableBlockedReason = State is ExtensionState.Stopped or ExtensionState.Failed && _loader.IsAnotherBuildActive(Extension)
            ? "Another build of this extension is enabled. Disable it first."
            : null;
    }

    [RelayCommand(CanExecute = nameof(CanEnableOrDisable))]
    async Task EnableOrDisable()
    {
        // An exception that is not caught on the UI thread stops vatSys.
        try
        {
            if (State == ExtensionState.Running)
            {
                await _loader.Stop(Extension);
            }
            else
            {
                await _loader.Start(Extension);
            }
        }
        catch (Exception ex)
        {
            _errorWindow.Show(ex.Message);
        }
    }

    // The loader removes the extension from the list. The Extension Manager then removes this item.
    [RelayCommand(CanExecute = nameof(CanUnloadOrReload))]
    async Task Unload()
    {
        try
        {
            await _loader.Unload(Extension);
        }
        catch (Exception ex)
        {
            _errorWindow.Show($"Cannot unload {Name}: {ex.Message}");
        }
    }

    // The loader puts the new build in the place of this extension. The Extension Manager then replaces this item.
    [RelayCommand(CanExecute = nameof(CanUnloadOrReload))]
    async Task Reload()
    {
        try
        {
            await _loader.Reload(Extension);
        }
        catch (Exception ex)
        {
            _errorWindow.Show($"Cannot reload {Name}: {ex.Message}");
        }
    }
}
