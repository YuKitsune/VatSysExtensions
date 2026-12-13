using System.Collections.Specialized;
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
}
