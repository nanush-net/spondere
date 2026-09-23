using CommunityToolkit.Mvvm.ComponentModel;

namespace Spondere.Client.UI.ViewModels;

public partial class StreamViewModel : ObservableObject
{
    [ObservableProperty]
    private string _name = "";
    [ObservableProperty]
    private bool _isRunning;
    [ObservableProperty]
    private bool _isActive;
}
