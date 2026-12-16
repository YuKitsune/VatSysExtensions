using System.Drawing;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using TagListExtension.ViewModels;
using TagListExtension.Views;
using vatsys;
using vatsys.Plugin;
using VatSysExtensions;
using VatSysExtensions.Core;
using VatSysExtensions.Hosting;
using VatSysExtensions.Messaging;
using VatSysExtensions.Windows;

namespace TagListExtension;

/// <summary>
/// Shows the quick tags in a list. Other plugins can show the list, and add or remove quick tags, with
/// <see cref="TagListMessages"/>.
/// </summary>
/// <remarks>
/// Only the vatSys Extension Host can load this plugin. vatSys cannot load it.
/// </remarks>
public class Extension : IExtension
{
#if DEBUG
    public const string Name = "Tag List - Debug";
#else
    public const string Name = "Tag List";
#endif

    /// <summary>
    /// The name that other plugins use to send messages to this plugin. Keep it the same as the ID in extension.json.
    /// </summary>
    public const string MailboxName = "dev.eoinmotherway.tag-list";

    const string WindowKey = "TagList";
    const string WindowTitle = "Tag List";

    // The actions that undo the start, in the opposite sequence of the start
    readonly Stack<Action> _stopActions = new();

    IGuiInvoker _guiInvoker = null!;
    IErrorWindow _errorWindow = null!;
    IPluginMessenger _messenger = null!;
    WindowManager _windowManager = null!;
    ToolStripMenuItem _tagListMenuItem = null!;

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

        _guiInvoker = serviceProvider.GetRequiredService<IGuiInvoker>();
        _errorWindow = serviceProvider.GetRequiredService<IErrorWindow>();
        _messenger = serviceProvider.GetRequiredService<IPluginMessenger>();
        _windowManager = serviceProvider.GetRequiredService<WindowManager>();

        _tagListMenuItem = AddMenuItem("Tag List", ToggleTagList);

        // The view model tells the plugin when the window shows and closes, also when the window closes for a reason
        // that is not a toggle. The messages come on the UI thread.
        WeakReferenceMessenger.Default.Register<Extension, TagListOpenedMessage>(this, (plugin, _) => plugin.ShowState(isOpen: true));
        WeakReferenceMessenger.Default.Register<Extension, TagListClosedMessage>(this, (plugin, _) => plugin.ShowState(isOpen: false));
        _stopActions.Push(() => WeakReferenceMessenger.Default.UnregisterAll(this));

        // The service provider disposes the messenger when the plugin stops
        _messenger.Subscribe(TagListMessages.Toggle, ToggleTagList);
        _messenger.Subscribe(TagListMessages.AddQuickTag, OpenQuickTagWindow);
        _messenger.Subscribe(TagListMessages.RemoveQuickTag, RemoveSelectedQuickTag);

        _messenger.Start();

        // vatSys does not send events for the quick tags and the radar tracks. Thus, the patches send the events.
        try
        {
            VatSysPatches.Apply(_errorWindow);
            _stopActions.Push(VatSysPatches.Remove);
        }
        catch (Exception ex)
        {
            _errorWindow.Show($"Cannot send the vatSys events: {ex.Message}. The Tag List does not show the changes.");
        }

        _stopActions.Push(() => _windowManager.Close(WindowKey));
        return Task.CompletedTask;
    }

    public Task StopAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        while (_stopActions.Count > 0)
            _stopActions.Pop()();

        return Task.CompletedTask;
    }

    // Adds an item to the vatSys Tools menu. The click occurs on the UI thread.
    ToolStripMenuItem AddMenuItem(string text, Action click)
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
            CustomToolStripMenuItemCategory.Tools,
            item));

        // vatSys has no method to remove a custom menu item. Thus, remove it from the menu that vatSys put it in.
        _stopActions.Push(() =>
        {
            item.Owner?.Items.Remove(item);
            item.Dispose();
        });

        return item;
    }

    // The window manager opens and closes the window on the UI thread. Thus, this method can run on any thread.
    void ToggleTagList()
    {
        _windowManager.Toggle(
            WindowKey,
            WindowTitle,
            windowHandle => new TagList(new TagListViewModel(WeakReferenceMessenger.Default, windowHandle, _guiInvoker, _errorWindow)),
            new WindowOptions { Size = WindowSize.Absolute(300, 300), CanClose = true, CanMinimise = false });
    }

    // These actions can come from a menu item on the UI thread, or from a message on a background thread. They change
    // the UI or the vatSys state, thus they run on the UI thread. On the UI thread, InvokeOnGUI runs the action
    // immediately.

    void OpenQuickTagWindow()
    {
        _guiInvoker.InvokeOnGUI(mainForm =>
        {
            // A quick tag is only for a radar track that is not coupled to a flight plan. vatSys uses the same rule to
            // enable Tools, Quick Tag.
            var selectedTrack = MMI.SelectedTrack;
            if (selectedTrack?.SourceData is not RDP.RadarTrack || selectedTrack.GetFDR() is not null)
                return;

            var screen = Screen.FromControl(mainForm).WorkingArea;
            using var window = CreateQuickTagWindow(selectedTrack.GetRadarTrack());
            window.StartPosition = FormStartPosition.Manual;
            window.Location = new Point(
                screen.Left + (screen.Width - window.Width) / 2,
                screen.Top + (screen.Height - window.Height) / 2);

            window.ShowDialog();
        });
    }

    void RemoveSelectedQuickTag()
    {
        _guiInvoker.InvokeOnGUI(_ =>
        {
            var selectedTrack = MMI.SelectedTrack;
            if (selectedTrack?.SourceData is not RDP.RadarTrack)
                return;

            RDP.RemoveQuickTag(selectedTrack.GetQuickTag());

            // vatSys does not change the state of the track when the quick tag is removed. Thus, do the same as vatSys
            // and set the state again, so that the track is not shown as jurisdiction.
            MMI.SetTrackState(selectedTrack);
        });
    }

    Form CreateQuickTagWindow(RDP.RadarTrack radarTrack)
    {
        const string quickTagWindowTypeName = "vatsys.QuickTagWindow";
        var type = typeof(MMI).Assembly.GetType(quickTagWindowTypeName)
                   ?? throw new TypeLoadException($"Cannot find the type {quickTagWindowTypeName}");

        try
        {
            return (Form)Activator.CreateInstance(type, radarTrack);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            // Show the exception from vatSys, and not the exception from reflection
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    // Shows the state in the Tools menu, and tells the other plugins (for example, the Tag List button of the Eurocat
    // Menus plugin) that the Tag List is shown or hidden
    void ShowState(bool isOpen)
    {
        _tagListMenuItem.Checked = isOpen;
        SendState(isOpen ? TagListMessages.Opened : TagListMessages.Closed);
    }

    void SendState(string messageType)
    {
        try
        {
            _messenger.Broadcast(messageType);
        }
        catch (Exception ex)
        {
            _errorWindow.Show($"Cannot send the state of the Tag List: {ex.Message}");
        }
    }
}
