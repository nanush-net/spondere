using CommunityToolkit.Mvvm.ComponentModel;
using Spondere.Client.UI.Layout;

namespace Spondere.Client.UI.ViewModels;

public partial class StreamViewModel : ObservableObject
{
    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private StreamStatus _status = StreamStatus.Idle;

    [ObservableProperty]
    private bool _isActive;
}