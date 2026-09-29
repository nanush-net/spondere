using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Spondere.Client.UI.ViewModels;

public partial class InstanceViewModel : ObservableObject
{
    // The real instance ID (Promoted.InstanceRef - the shared entity).
    [ObservableProperty]
    private string _id = "";

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private bool _isExpanded;

    public ObservableCollection<StreamViewModel> Streams { get; } = [];

    // Command references set by RosterViewModel. The roster owns the
    // commands; the instance VM carries them so child rows (StreamRow)
    // can reach them through a single $parent[UserControl] binding hop
    // instead of walking two ItemsControl levels.
    public ICommand? CreateStreamCommand { get; set; }
    public ICommand? OpenStreamCommand { get; set; }

    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;
}