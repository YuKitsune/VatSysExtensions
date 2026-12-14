using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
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
        var button = (Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.IsOpen = true;
    }
}
