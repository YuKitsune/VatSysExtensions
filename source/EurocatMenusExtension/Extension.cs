using System.IO;
using System.Windows.Forms;
using CommunityToolkit.Mvvm.Messaging;
using EurocatMenusExtension.Configuration;
using EurocatMenusExtension.Shims;
using EurocatMenusExtension.ViewModels;
using EurocatMenusExtension.Views;
using Microsoft.Extensions.DependencyInjection;
using vatsys;
using vatsys.Plugin;
using VatSysExtensions;
using VatSysExtensions.Core;
using VatSysExtensions.Hosting;
using VatSysExtensions.Messaging;
using VatSysExtensions.Windows;

namespace EurocatMenusExtension;

/// <summary>
/// Replaces the vatSys menu bar with the Eurocat menus.
/// </summary>
/// <remarks>
/// Only the vatSys Extension Host can load this plugin. vatSys cannot load it.
/// </remarks>
public class Extension : IExtension
{
#if DEBUG
    /// <summary>
    /// The name of the directory in Profile\Plugins\Configs that can contain the configuration file.
    /// </summary>
    public const string Name = "Eurocat Menus - Debug";
#else
    /// <summary>
    /// The name of the directory in Profile\Plugins\Configs that can contain the configuration file.
    /// </summary>
    public const string Name = "Eurocat Menus";
#endif

    /// <summary>
    /// The name that other plugins use to send messages to this plugin. Keep it the same as the ID in extension.json.
    /// </summary>
    public const string MailboxName = "dev.eoinmotherway.eurocatmenus";

    static readonly TimeSpan DoubleAltPressInterval = TimeSpan.FromSeconds(1);

    // The text of the item in the vatSys Settings menu that shows the menus again
    const string ShowMenusItemText = "Eurocat Menus";

    // The text of the item in the vatSys Windows menu that shows or hides the menus
    const string ToggleMenusItemText = "Eurocat Menus";

    // The key of the vatSys main form in Application.OpenForms
    const string VatSysMainFormKey = "MainForm";

    // The actions that undo the start, in the opposite sequence of the start
    readonly Stack<Action> _stopActions = new();

    IServiceProvider _serviceProvider = null!;

    // The patch that opens this menu is applied before the menus are added. Thus, the menu is enabled only when the
    // menus show.
    CallsignMenu _callsignMenu = null!;

    public void ConfigureExtension(IServiceCollection services, ExtensionContext context)
    {
        services
            .AddErrorWindow(Name)
            .AddWindowManager()
            .AddPluginMessenger(MailboxName);
    }

    public Task StartAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        DpiAwareness.EnsureDpiAwareness();

        _serviceProvider = serviceProvider;

        var errorWindow = _serviceProvider.GetRequiredService<IErrorWindow>();
        _callsignMenu = new CallsignMenu(errorWindow);
        try
        {
            VatSysPatches.Apply(errorWindow, _callsignMenu);
            _stopActions.Push(VatSysPatches.Remove);
        }
        catch (Exception ex)
        {
            errorWindow.Show($"Cannot send the vatSys events: {ex.Message}. The menus do not show the changes.");
        }

        // Replace the menu bar when the message loop is idle, so that the click that started the plugin is complete
        Application.Idle += OnFirstIdle;
        _stopActions.Push(() => Application.Idle -= OnFirstIdle);

        return Task.CompletedTask;
    }

    public Task StopAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        while (_stopActions.Count > 0)
            _stopActions.Pop()();

        return Task.CompletedTask;
    }

    void OnFirstIdle(object sender, EventArgs e)
    {
        Application.Idle -= OnFirstIdle;

        // An exception that is not caught on the UI thread stops vatSys.
        try
        {
            ReplaceMenuBar();
        }
        catch (Exception ex)
        {
            _serviceProvider.GetRequiredService<IErrorWindow>().Show($"Cannot replace the vatSys menu bar: {ex.Message}");
        }
    }

    void ReplaceMenuBar()
    {
        var guiInvoker = _serviceProvider.GetRequiredService<IGuiInvoker>();
        var errorWindow = _serviceProvider.GetRequiredService<IErrorWindow>();
        var timeProvider = _serviceProvider.GetRequiredService<TimeProvider>();
        var messenger = _serviceProvider.GetRequiredService<IPluginMessenger>();
        var configuration = LoadConfiguration(errorWindow);

        // vatSys raises Application.Idle on the UI thread. The message filter must be added on the UI thread, because it
        // only receives the messages of that thread.
        var mainForm = Application.OpenForms[VatSysMainFormKey]
            ?? throw new InvalidOperationException("Cannot find the vatSys main form");

        var vatSysMenu = new VatSysMenu(
            mainForm.MainMenuStrip ?? throw new InvalidOperationException("Cannot find the vatSys menu bar"),
            errorWindow);

        var vatSysInternals = new VatSysInternals(mainForm);
        _stopActions.Push(vatSysInternals.Dispose);

        var menuBar = new MenuBarLayout(mainForm);

        var menuEvents = new MenuEvents(messenger, guiInvoker, errorWindow);

        // Make this before the menus are added, so that it sends the event when the vatSys menu bar is hidden
        var builtInEvents = new BuiltInEvents(menuEvents, menuBar, guiInvoker);
        _stopActions.Push(builtInEvents.Dispose);

        var vatSysMessenger = WeakReferenceMessenger.Default;
        var topMenuViewModel = new TopMenuViewModel(
            vatSysMenu,
            vatSysInternals,
            timeProvider,
            vatSysMessenger,
            guiInvoker,
            errorWindow);
        _stopActions.Push(topMenuViewModel.Dispose);

        // The toggle buttons subscribe to their events. Thus, start the messenger after the items are made.
        var bottomMenuItemFactory = new BottomMenuItemFactory(
            vatSysMenu,
            vatSysInternals,
            menuEvents,
            messenger,
            errorWindow);
        _stopActions.Push(bottomMenuItemFactory.Dispose);

        var bottomMenuItems = bottomMenuItemFactory.CreateItems(configuration.BottomMenu);
        var bottomMenuViewModel = new BottomMenuViewModel(bottomMenuItems);

        // The shims do the work of other plugins until those plugins handle their own messages. They subscribe to
        // their messages, thus make them before the messenger starts. The service provider disposes the messenger when
        // the plugin stops.
        _ = new CpdlcShim(vatSysMenu, menuEvents, messenger, vatSysMessenger, guiInvoker);
        _ = new MaestroShim(vatSysMenu, messenger, guiInvoker);

        // The built-in message handlers, the Strip Setup window, and full screen also subscribe to their messages
        _ = new BuiltInMessageHandlers(vatSysMenu, menuBar, messenger, guiInvoker);
        _ = new StripSetupWindow(vatSysMenu, menuEvents, messenger, vatSysMessenger, guiInvoker);

        var fullScreenMode = new FullScreenMode(mainForm, menuEvents, messenger, guiInvoker);
        _stopActions.Push(fullScreenMode.Dispose);

        messenger.Start();
        builtInEvents.SendCurrentState();

        menuBar.AddMenus(new TopMenu(topMenuViewModel), new BottomMenu(bottomMenuViewModel));
        _stopActions.Push(menuBar.RemoveMenus);

        // When the menus are hidden, use the built-in aircraft menu
        _callsignMenu.IsEnabled = menuBar.AreMenusVisible;
        menuBar.AreMenusVisibleChanged += (_, _) => _callsignMenu.IsEnabled = menuBar.AreMenusVisible;

        var doubleAltPressFilter = new DoubleAltPressFilter(timeProvider, DoubleAltPressInterval, () =>
        {
            // An exception that is not caught on the UI thread stops vatSys.
            try
            {
                menuBar.ToggleVatSysMenu();
            }
            catch (Exception ex)
            {
                errorWindow.Show($"Cannot show or hide the vatSys menu bar: {ex.Message}");
            }
        });

        Application.AddMessageFilter(doubleAltPressFilter);
        _stopActions.Push(() => Application.RemoveMessageFilter(doubleAltPressFilter));

        AddShowMenusItem(menuBar, errorWindow);
        AddToggleMenusItem(menuBar, errorWindow);
    }

    // Shows or hides the menus from the vatSys Windows menu. The check mark shows if the menus show.
    void AddToggleMenusItem(MenuBarLayout menuBar, IErrorWindow errorWindow)
    {
        var item = new ToolStripMenuItem(ToggleMenusItemText) { Checked = menuBar.AreMenusVisible };
        menuBar.AreMenusVisibleChanged += (_, _) => item.Checked = menuBar.AreMenusVisible;
        item.Click += (_, _) =>
        {
            // An exception that is not caught on the UI thread stops vatSys.
            try
            {
                menuBar.ToggleMenus();
            }
            catch (Exception ex)
            {
                errorWindow.Show($"Cannot show or hide the menus: {ex.Message}");
            }
        };

        AddMenuItem(CustomToolStripMenuItemCategory.Windows, item);
    }

    // When the menus are hidden, the vatSys menu bar shows. This item shows the menus again.
    void AddShowMenusItem(MenuBarLayout menuBar, IErrorWindow errorWindow)
    {
        var item = new ToolStripMenuItem(ShowMenusItemText);
        item.Click += (_, _) =>
        {
            // An exception that is not caught on the UI thread stops vatSys.
            try
            {
                menuBar.ShowMenus();
            }
            catch (Exception ex)
            {
                errorWindow.Show($"Cannot show the menus: {ex.Message}");
            }
        };

        AddMenuItem(CustomToolStripMenuItemCategory.Settings, item);
    }

    void AddMenuItem(CustomToolStripMenuItemCategory category, ToolStripMenuItem item)
    {
        MMI.AddCustomMenuItem(new CustomToolStripMenuItem(CustomToolStripMenuItemWindowType.Main, category, item));

        // vatSys has no method to remove a custom menu item. Thus, remove it from the menu that vatSys put it in.
        _stopActions.Push(() =>
        {
            item.Owner?.Items.Remove(item);
            item.Dispose();
        });
    }

    // If the configuration cannot be read, the bottom menu has no items
    MenuConfiguration LoadConfiguration(IErrorWindow errorWindow)
    {
        try
        {
            return MenuConfigurationLoader.Load(GetPluginDirectory());
        }
        catch (Exception ex)
        {
            errorWindow.Show($"Cannot read {MenuConfigurationLoader.FileName}: {ex.Message}");
            return new MenuConfiguration();
        }
    }

    // The extension host loads the assembly from bytes, thus the assembly has no location. The extension host gives the
    // path of the file.
    string GetPluginDirectory()
    {
        return Path.GetDirectoryName(_serviceProvider.GetRequiredService<ExtensionContext>().AssemblyPath);
    }
}
