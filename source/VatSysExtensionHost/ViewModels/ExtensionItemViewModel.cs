using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VatSysExtensions.Core;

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
    bool canUnload;

    // A reload replaces an extension that runs. To load a new build of an extension that does not run, unload it and add it
    // again.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReloadCommand))]
    bool canReload;

    // Tells the user why the extension cannot be enabled, or null if it can be enabled
    [ObservableProperty] string? enableBlockedReason;

    // Example data for the XAML designer. Do not use at runtime.
    public ExtensionItemViewModel(string name, string developer, string id, string version, string source, ExtensionState state)
    {
        Name = name;
        Developer = developer;
        Id = id;
        Version = version;
        Source = source;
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
        Version = extension.Version.ToFullString();
        var isPackage = string.Equals(
            Path.GetExtension(extension.SourcePath),
            ExtensionPackageCache.PackageExtension,
            StringComparison.OrdinalIgnoreCase);
        Source = isPackage ? extension.SourcePath : Path.GetDirectoryName(extension.SourcePath);
        Refresh();
    }

    internal LoadedExtension Extension { get; } = null!;

    public string Name { get; }

    public string Developer { get; }

    public string Id { get; }

    public string Version { get; }

    /// <summary>
    /// The <c>.vsext</c> file of the extension, or the directory of the extension if it is not a package.
    /// </summary>
    public string Source { get; }

    public string StateText => Extension?.DisallowedReason is not null && State == ExtensionState.Stopped ? "Disallowed" : State switch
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
        CanUnload = State is ExtensionState.Stopped or ExtensionState.Running or ExtensionState.Failed;
        CanReload = State == ExtensionState.Running;
        EnableBlockedReason = State switch
        {
            ExtensionState.Stopped or ExtensionState.Failed when Extension.DisallowedReason is not null =>
                $"The profile does not allow this extension: {Extension.DisallowedReason}",
            ExtensionState.Stopped or ExtensionState.Failed when _loader.IsAnotherBuildActive(Extension) =>
                "Another build of this extension is enabled. Disable it first.",
            _ => null
        };

        // The text depends on the reason too, and the reason can change without a change to the state
        OnPropertyChanged(nameof(StateText));
    }

    [RelayCommand(CanExecute = nameof(CanEnableOrDisable))]
    async Task EnableOrDisable()
    {
        // An exception that is not caught on the UI thread stops vatSys.
        try
        {
            if (State == ExtensionState.Running)
            {
                if (!ConfirmStopOfDependents("Disable"))
                    return;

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
    [RelayCommand(CanExecute = nameof(CanUnload))]
    async Task Unload()
    {
        try
        {
            if (!ConfirmStopOfDependents("Unload"))
                return;

            await _loader.Unload(Extension);
        }
        catch (Exception ex)
        {
            _errorWindow.Show($"Cannot unload {Name}: {ex.Message}");
        }
    }

    // The loader puts the new build in the place of this extension. The Extension Manager then replaces this item.
    [RelayCommand(CanExecute = nameof(CanReload))]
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

    // Opens the source in Explorer. For a package, Explorer selects the file.
    [RelayCommand]
    void OpenFileLocation()
    {
        try
        {
            var arguments = File.Exists(Source) ? $"/select,\"{Source}\"" : $"\"{Source}\"";
            Process.Start("explorer.exe", arguments);
        }
        catch (Exception ex)
        {
            _errorWindow.Show($"Cannot open the location of {Name}: {ex.Message}");
        }
    }

    // The extensions that depend on this extension also stop. Asks the user to confirm if there are any.
    bool ConfirmStopOfDependents(string action)
    {
        var dependents = _loader.GetRunningDependents(Extension);
        if (dependents.Count == 0)
            return true;

        var names = string.Join(", ", dependents.Select(d => d.Name));
        var result = MessageBox.Show(
            $"These extensions depend on {Name}, and they will also be disabled: {names}. Do you want to continue?",
            $"{action} {Name}",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        return result == DialogResult.Yes;
    }
}
