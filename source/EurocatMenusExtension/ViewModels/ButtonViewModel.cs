using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace EurocatMenusExtension.ViewModels;

/// <summary>
/// A button that does an action.
/// </summary>
public partial class ButtonViewModel(string text, Action click) : ObservableObject, IBottomMenuItem
{
    public string Text { get; } = text;

    [RelayCommand]
    void Click() => click();
}
