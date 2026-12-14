using System.Collections.ObjectModel;
using System.Windows.Forms;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using VatSysExtensions;
using Clipboard = System.Windows.Clipboard;

namespace VatSysExtensionHost.ViewModels;

/// <summary>
/// The list of the loaded extensions, and the details and the log of the selected extension.
/// </summary>
/// <remarks>
/// Make this class on the UI thread.
/// </remarks>
public partial class ExtensionManagerViewModel : ObservableObject, IDisposable
{
    // The extensions can write logs on all threads. If each entry posted to the UI thread, an extension that writes many logs
    // could fill the message queue of the UI thread. Thus, the view model gets the new entries at an interval.
    static readonly TimeSpan LogRefreshInterval = TimeSpan.FromMilliseconds(500);

    readonly ExtensionLoader _loader = null!;
    readonly IErrorWindow _errorWindow = null!;
    readonly DispatcherTimer _logRefreshTimer = null!;

    // The index of the next entry to get from the log of the selected extension
    long _nextLogIndex;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearLogCommand))]
    ExtensionItemViewModel? selectedExtension;

    [ObservableProperty] LogLevel minimumLogLevel = LogLevel.Information;

    public ObservableCollection<ExtensionItemViewModel> Extensions { get; } = [];

    /// <summary>
    /// The entries in the log of the selected extension that have <see cref="MinimumLogLevel"/> or a higher level.
    /// </summary>
    public ObservableCollection<LogEntry> LogEntries { get; } = [];

    public IReadOnlyList<LogLevel> LogLevels { get; } =
    [
        LogLevel.Trace,
        LogLevel.Debug,
        LogLevel.Information,
        LogLevel.Warning,
        LogLevel.Error,
        LogLevel.Critical
    ];

    // Example data for the XAML designer. Do not use at runtime.
    public ExtensionManagerViewModel()
    {
        Extensions.Add(new ExtensionItemViewModel("My Extension", "Example Developer", "dev.example.my-extension", "1.2.0", @"C:\Extensions\MyExtension-1.2.0.vsext", ExtensionState.Stopped));
        Extensions.Add(new ExtensionItemViewModel("My Extension", "Example Developer", "dev.example.my-extension", "1.3.0-beta", @"C:\Dev\MyExtension\extension.json", ExtensionState.Running));
        Extensions.Add(new ExtensionItemViewModel("Other Extension", "Unknown", "dev.example.other-extension", "0.1.0", @"C:\Extensions\OtherExtension-0.1.0.vsext", ExtensionState.Failed));
        SelectedExtension = Extensions[1];
        LogEntries.Add(new LogEntry(DateTimeOffset.UtcNow, LogLevel.Information, "ExtensionHost", "Started", null));
        LogEntries.Add(new LogEntry(DateTimeOffset.UtcNow, LogLevel.Warning, "MyExtension.Extension", "Cannot find the menu item", null));
    }

    internal ExtensionManagerViewModel(ExtensionLoader loader, IErrorWindow errorWindow)
    {
        _loader = loader;
        _errorWindow = errorWindow;

        SyncExtensions();
        _loader.Changed += OnLoaderChanged;

        _logRefreshTimer = new DispatcherTimer { Interval = LogRefreshInterval };
        _logRefreshTimer.Tick += (_, _) => AddNewLogEntries();
        _logRefreshTimer.Start();
    }

    // The loader raises the event on the UI thread
    void OnLoaderChanged(object sender, EventArgs e) => SyncExtensions();

    // Makes the items the same as the extensions of the loader, in the same sequence. A change to one extension can change if
    // the extensions with the same ID can start, thus refresh all the items.
    void SyncExtensions()
    {
        var selectedIndex = SelectedExtension is null ? -1 : Extensions.IndexOf(SelectedExtension);

        for (var i = Extensions.Count - 1; i >= 0; i--)
        {
            if (!_loader.Extensions.Contains(Extensions[i].Extension))
                Extensions.RemoveAt(i);
        }

        for (var i = 0; i < _loader.Extensions.Count; i++)
        {
            if (i >= Extensions.Count || Extensions[i].Extension != _loader.Extensions[i])
                Extensions.Insert(i, new ExtensionItemViewModel(_loader.Extensions[i], _loader, _errorWindow));
        }

        foreach (var extension in Extensions)
            extension.Refresh();

        // If the selected extension was unloaded, select the extension in its place. After a reload, this is the new build.
        if (SelectedExtension is not null && Extensions.Contains(SelectedExtension))
            return;

        SelectedExtension = selectedIndex < 0 || Extensions.Count == 0
            ? null
            : Extensions[Math.Min(selectedIndex, Extensions.Count - 1)];
    }

    partial void OnSelectedExtensionChanged(ExtensionItemViewModel? value) => ResetLogEntries();

    partial void OnMinimumLogLevelChanged(LogLevel value) => ResetLogEntries();

    void ResetLogEntries()
    {
        LogEntries.Clear();
        _nextLogIndex = 0;
        AddNewLogEntries();
    }

    void AddNewLogEntries()
    {
        if (SelectedExtension is null)
            return;

        var (entries, nextIndex) = SelectedExtension.Extension.Log.GetEntries(_nextLogIndex);
        _nextLogIndex = nextIndex;

        foreach (var entry in entries.Where(e => e.Level >= MinimumLogLevel))
            LogEntries.Add(entry);

        // Keep the same number of entries as the log
        while (LogEntries.Count > ExtensionLog.MaxEntries)
            LogEntries.RemoveAt(0);
    }

    [RelayCommand]
    void AddExtension()
    {
        // An exception that is not caught on the UI thread stops vatSys.
        try
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Add Extension",
                Filter = $"Extensions (*{ExtensionPackageCache.PackageExtension}; {ExtensionManifest.FileName})|*{ExtensionPackageCache.PackageExtension};{ExtensionManifest.FileName}",
                CheckFileExists = true
            };

            if (dialog.ShowDialog() != DialogResult.OK)
                return;

            // The loader raises Changed, and SyncExtensions adds the items
            var newExtension = _loader.Load(dialog.FileName);
            SelectedExtension = Extensions.First(e => e.Extension == newExtension);
        }
        catch (Exception ex)
        {
            _errorWindow.Show($"Cannot add the extension: {ex.Message}");
        }
    }

    bool CanClearLog() => SelectedExtension is not null;

    [RelayCommand(CanExecute = nameof(CanClearLog))]
    void ClearLog()
    {
        SelectedExtension?.Extension.Log.Clear();
        LogEntries.Clear();
    }

    // Copies the entries that show
    [RelayCommand]
    void CopyLog()
    {
        if (LogEntries.Count == 0)
            return;

        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine, LogEntries.Select(e => e.Text)));
        }
        catch (Exception ex)
        {
            // Another application can lock the clipboard
            _errorWindow.Show($"Cannot copy the log: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _loader.Changed -= OnLoaderChanged;
        _logRefreshTimer.Stop();
    }
}
