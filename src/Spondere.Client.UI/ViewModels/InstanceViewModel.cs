using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Spondere.Client.UI.ViewModels;

public partial class InstanceViewModel : ObservableObject
{
    [ObservableProperty]
    private string _name = "";
    [ObservableProperty]
    private bool _isRunning;
    [ObservableProperty]
    private bool _isExpanded;

    public ObservableCollection<StreamViewModel> Streams { get; } = [];

    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;
}
