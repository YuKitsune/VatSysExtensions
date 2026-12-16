using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using VatSysExtensionHost.ViewModels;

namespace VatSysExtensionHost.Views;

public partial class ExtensionManager : UserControl
{
    public ExtensionManager(ExtensionManagerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        // Show the newest log entry
        viewModel.LogEntries.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is { Count: > 0 })
                LogList.ScrollIntoView(e.NewItems[e.NewItems.Count - 1]);
        };
    }

    // A context menu usually opens with a right-click. The Actions button opens it with a left-click.
    void OnActionsButtonClick(object sender, RoutedEventArgs e)
    {
        var button = (ToggleButton)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.IsOpen = true;
    }

    // While the menu is open, the button is pressed, and it does not get the mouse. Thus, a click on the button is a
    // click outside the menu. Then the menu closes, and the button does not open it again.
    void OnActionsMenuOpened(object sender, RoutedEventArgs e)
    {
        var button = (ToggleButton)((ContextMenu)sender).PlacementTarget;
        button.IsChecked = true;
        button.IsHitTestVisible = false;
    }

    void OnActionsMenuClosed(object sender, RoutedEventArgs e)
    {
        var button = (ToggleButton)((ContextMenu)sender).PlacementTarget;
        button.IsChecked = false;
        button.IsHitTestVisible = true;
    }
}
