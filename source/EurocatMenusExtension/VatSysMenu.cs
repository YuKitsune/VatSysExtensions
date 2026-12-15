using System.Windows.Forms;
using VatSysExtensions.Core;

namespace EurocatMenusExtension;

/// <summary>
/// The vatSys menu bar. The vatSys menu bar is hidden, but its items still work.
/// The buttons click these items, so that vatSys does the work and keeps its menu bar correct.
/// </summary>
/// <remarks>
/// vatSys does not make the menu items public. Thus, this class finds them by their names. A vatSys update can change
/// these names. Then this class throws an exception.
/// </remarks>
public class VatSysMenu(MenuStrip menuStrip, IErrorWindow errorWindow)
{
    // A plugin menu item that has a custom category is in a top-level menu item with this name
    const string PluginCategorySuffix = "MenuItem";

    /// <summary>
    /// Gets a vatSys menu item, for example <c>flightPlanToolStripMenuItem</c>.
    /// </summary>
    public ToolStripMenuItem GetItem(string name)
    {
        return menuStrip.Items.Find(name, searchAllChildren: true).OfType<ToolStripMenuItem>().FirstOrDefault()
            ?? throw new InvalidOperationException($"Cannot find the vatSys menu item {name}");
    }

    /// <summary>
    /// Gets the top-level menu item that vatSys makes for a custom plugin category (for example, <c>CPDLC</c>).
    /// Gives <c>null</c> if the plugin is not loaded.
    /// </summary>
    public ToolStripMenuItem? FindPluginCategory(string category)
    {
        return menuStrip.Items[category + PluginCategorySuffix] as ToolStripMenuItem;
    }

    public void Click(string name)
    {
        GetItem(name).PerformClick();
    }

    /// <summary>
    /// Makes popup menu items from the children of a vatSys menu item.
    /// </summary>
    /// <param name="parent">The vatSys menu item.</param>
    /// <param name="replacements">
    /// Popup menu items to use in place of some children, by the names of the children. Use this when a child must
    /// work differently from the vatSys menu item.
    /// </param>
    public IReadOnlyList<PopupMenuItem> GetPopupMenuItems(
        ToolStripMenuItem parent,
        IReadOnlyDictionary<string, PopupMenuItem>? replacements = null)
    {
        var items = new List<PopupMenuItem>();
        foreach (ToolStripItem item in parent.DropDownItems)
        {
            if (!item.Available)
                continue;

            if (replacements is not null && replacements.TryGetValue(item.Name, out var replacement))
            {
                items.Add(replacement);
                continue;
            }

            switch (item)
            {
                case ToolStripSeparator:
                    items.Add(PopupMenuItem.Separator);
                    break;
                case ToolStripMenuItem menuItem:
                    items.Add(GetPopupMenuItem(menuItem));
                    break;

                // vatSys puts text fields in some menus (for example, Info, Find). The popup menu shows an item with
                // the name of the menu (for example, Find...) that opens a text box.
                case ToolStripControlHost { Control: TextBox textField }:
                    items.Add(GetTextInputItem(textField, parent.Text + "...", title: null));
                    break;
            }
        }

        return items;
    }

    /// <summary>
    /// Makes a text input item from the text field in a vatSys menu item (for example, Windows, ATIS, Request).
    /// When Enter is pressed, vatSys gets the text, the same as when Enter is pressed in its text field.
    /// </summary>
    /// <param name="parent">The vatSys menu item that contains the text field.</param>
    /// <param name="header">The text of the item.</param>
    /// <param name="title">The text above the text box, or <c>null</c> for no title.</param>
    public PopupMenuItem GetTextInputItem(ToolStripMenuItem parent, string header, string? title)
    {
        var textField = parent.DropDownItems
            .OfType<ToolStripControlHost>()
            .Select(host => host.Control)
            .OfType<TextBox>()
            .FirstOrDefault()
            ?? throw new InvalidOperationException($"Cannot find the text field in the vatSys menu item {parent.Name}");

        return GetTextInputItem(textField, header, title);
    }

    PopupMenuItem GetTextInputItem(TextBox textField, string header, string? title)
    {
        return PopupMenuItem.TextInput(
            header,
            title,
            text => Submit(textField, text),
            textField.MaxLength,
            textField.CharacterCasing == CharacterCasing.Upper);
    }

    /// <summary>
    /// Makes a popup menu item from a vatSys menu item. A click on the popup menu item clicks the vatSys menu item.
    /// </summary>
    public PopupMenuItem GetPopupMenuItem(ToolStripMenuItem item, string? header = null)
    {
        var children = GetPopupMenuItems(item);
        return new PopupMenuItem(
            header ?? item.Text,
            children.Count == 0 ? () => PerformClick(item) : null,

            // vatSys uses the Indeterminate state for unread messages, and does not show them as checked
            () => item.CheckState == CheckState.Checked,
            item.Enabled,
            children,

            // vatSys keeps the number of unread messages in the tag of some items (for example, Messages, System)
            item.Tag is int unreadCount ? unreadCount : 0);
    }

    // Puts the text in the vatSys text field, and presses Enter in it. The vatSys text field does its action when it
    // gets Enter as a key press. A key press can only be sent with its protected method, thus use reflection.
    void Submit(TextBox textField, string text)
    {
        try
        {
            textField.Text = text;
            Reflection.InvokeMethod(textField, "OnKeyPress", new KeyPressEventArgs('\r'));
        }
        catch (Exception ex)
        {
            errorWindow.Show($"Cannot send the text to vatSys: {ex.Message}");
        }
    }

    // An exception that is not caught on the UI thread stops vatSys.
    void PerformClick(ToolStripMenuItem item)
    {
        try
        {
            item.PerformClick();
        }
        catch (Exception ex)
        {
            errorWindow.Show($"Cannot do {item.Text}: {ex.Message}");
        }
    }
}
