using System.ComponentModel.Composition;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using vatsys;
using vatsys.Plugin;
using VatSysExtensionHost.ViewModels;
using VatSysExtensionHost.Views;
using VatSysExtensions;
using VatSysExtensions.Core;
using VatSysExtensions.Messaging;
using VatSysExtensions.Windows;

namespace VatSysExtensionHost;

/// <summary>
/// Loads the installed extensions when vatSys starts, and starts and stops them while vatSys runs. The Extension Manager
/// window shows the loaded extensions. See <see cref="ExtensionLoader"/>.
/// </summary>
[Export(typeof(IPlugin))]
public class Plugin : IPlugin
{
#if DEBUG
    public const string Name = "Extension Host - Debug";
#else
    public const string Name = "Extension Host";
#endif

    /// <summary>
    /// The name that other plugins use to send messages to the extension host.
    /// </summary>
    public const string MailboxName = "dev.eoinmotherway.extension-host";

    /// <summary>
    /// Opens the Extension Manager, or focuses it if it is open. The message has no data.
    /// </summary>
    public const string OpenExtensionManagerMessage = "dev.eoinmotherway.extension-host.open-extension-manager";

    const string WindowKey = "ExtensionManager";
    const string WindowTitle = "Extension Manager";

    static readonly WindowOptions ExtensionManagerWindowOptions = new()
    {
        Size = WindowSize.Absolute(800, 500),
        MinimumSize = new System.Windows.Size(500, 300),
        CanClose = true,
        CanMinimise = false
    };

    readonly IErrorWindow _errorWindow;
    readonly WindowManager _windowManager;
    readonly ExtensionLoader _loader;

    string IPlugin.Name => Name;

    public Plugin()
    {
        DpiAwareness.EnsureDpiAwareness();

        var serviceProvider = new ServiceCollection()
            .AddLogging()
            .AddErrorWindow(Name)
            .AddWindowManager()
            .AddPluginMessenger(MailboxName)
            .BuildServiceProvider();

        _errorWindow = serviceProvider.GetRequiredService<IErrorWindow>();
        _windowManager = serviceProvider.GetRequiredService<WindowManager>();
        _loader = new ExtensionLoader(
            _errorWindow,
            new ExtensionPackageCache(ExtensionLocations.GetCacheDirectory("Packages")),
            new ProfileManifestLoader(ExtensionLocations.GetCacheDirectory("ProfileManifests")));

        AddMenuItem(WindowTitle, ToggleExtensionManager);
        Application.ApplicationExit += OnApplicationExit;

        // Other plugins can open the Extension Manager (for example, the Extensions button of the Eurocat menus). The
        // window manager opens the window on the UI thread.
        var messenger = serviceProvider.GetRequiredService<IPluginMessenger>();
        messenger.Subscribe(OpenExtensionManagerMessage, _ => OpenExtensionManager());
        messenger.Start();

        // vatSys loads the plugins while it creates the main form. The extensions can change the main form, thus load them
        // when the message loop is idle for the first time.
        Application.Idle += OnFirstIdle;
    }

    async void OnFirstIdle(object sender, EventArgs e)
    {
        Application.Idle -= OnFirstIdle;

        // An exception that is not caught in an async void method stops vatSys.
        try
        {
            await _loader.LoadInstalledExtensions();
        }
        catch (Exception ex)
        {
            _errorWindow.Show($"Cannot load the installed extensions: {ex.Message}");
        }
    }

    // Adds an item to the vatSys Settings menu. The click occurs on the UI thread.
    void AddMenuItem(string text, Action click)
    {
        var item = new ToolStripMenuItem(text);
        item.Click += (_, _) =>
        {
            // An exception that is not caught on the UI thread stops vatSys.
            try
            {
                click();
            }
            catch (Exception ex)
            {
                _errorWindow.Show(ex.Message);
            }
        };

        MMI.AddCustomMenuItem(new CustomToolStripMenuItem(
            CustomToolStripMenuItemWindowType.Main,
            CustomToolStripMenuItemCategory.Settings,
            item));
    }

    void ToggleExtensionManager()
    {
        _windowManager.Toggle(WindowKey, WindowTitle, CreateExtensionManager, ExtensionManagerWindowOptions);
    }

    void OpenExtensionManager()
    {
        _windowManager.OpenOrFocus(WindowKey, WindowTitle, CreateExtensionManager, ExtensionManagerWindowOptions);
    }

    // The window manager makes the view on the UI thread, thus the view model is made on the UI thread
    ExtensionManager CreateExtensionManager(IWindowHandle windowHandle)
    {
        return new ExtensionManager(new ExtensionManagerViewModel(_loader, _errorWindow));
    }

    void OnApplicationExit(object sender, EventArgs e)
    {
        // An exception that is not caught on the UI thread stops vatSys.
        try
        {
            _loader.StopAll();
        }
        catch (Exception ex)
        {
            _errorWindow.Show($"Cannot stop the extensions: {ex.Message}");
        }
    }

    public void OnFDRUpdate(FDP2.FDR updated) { }

    public void OnRadarTrackUpdate(RDP.RadarTrack updated) { }
}
