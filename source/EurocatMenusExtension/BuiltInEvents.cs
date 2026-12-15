using System.Text.Json.Nodes;
using vatsys;
using VatSysExtensions.Windows;

namespace EurocatMenusExtension;

/// <summary>
/// Sends the built-in events for the state of vatSys and of this plugin: the strip sort mode and the vatSys menu bar.
/// </summary>
/// <remarks>
/// Make this class before the menus are added, so that it sends the event when the vatSys menu bar is hidden. Call
/// <see cref="SendCurrentState"/> after the items subscribe to the events. Dispose it to unsubscribe from the vatSys
/// event.
/// </remarks>
public class BuiltInEvents : IDisposable
{
    // The payload is { "mode": "Alpha" }, { "mode": "Time" }, or { "mode": "Level" }
    const string StripSortModeChangedEvent = "dev.eoinmotherway.eurocatmenus.strip-sort-mode-changed";

    const string VatSysMenuShownEvent = "dev.eoinmotherway.eurocatmenus.default-menu-shown";
    const string VatSysMenuHiddenEvent = "dev.eoinmotherway.eurocatmenus.default-menu-hidden";

    // The vatSys event is internal. Thus, use reflection.
    const string StripSortModeChangedVatSysEvent = "StripSortModeChanged";

    readonly MenuEvents _events;
    readonly EventHandler _stripSortModeChangedHandler;

    public BuiltInEvents(MenuEvents events, MenuBarLayout menuBarLayout, IGuiInvoker guiInvoker)
    {
        _events = events;

        menuBarLayout.IsVatSysMenuVisibleChanged += (_, _) =>
            events.Raise(menuBarLayout.IsVatSysMenuVisible ? VatSysMenuShownEvent : VatSysMenuHiddenEvent);

        // vatSys changes the strip sort mode from the Strip Setup window, and when the position changes. Thus, send the
        // event on the UI thread.
        _stripSortModeChangedHandler = (_, _) => guiInvoker.InvokeOnGUI(_ => SendStripSortMode());
        Reflection.AddStaticEventHandler(typeof(MMI), StripSortModeChangedVatSysEvent, _stripSortModeChangedHandler);
    }

    public void Dispose()
    {
        Reflection.RemoveStaticEventHandler(typeof(MMI), StripSortModeChangedVatSysEvent, _stripSortModeChangedHandler);
    }

    /// <summary>
    /// Sends the events for the state when the plugin starts. Then the menu shows the state of the profile, also if it
    /// is not the same as the default in the configuration.
    /// </summary>
    public void SendCurrentState()
    {
        SendStripSortMode();
    }

    void SendStripSortMode()
    {
        _events.Raise(StripSortModeChangedEvent, new JsonObject { ["mode"] = MMI.StripSortMode.ToString() });
    }
}
