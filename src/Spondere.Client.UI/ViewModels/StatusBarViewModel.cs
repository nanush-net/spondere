using CommunityToolkit.Mvvm.ComponentModel;

namespace Spondere.Client.UI.ViewModels;

public partial class StatusBarViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isConnectedToServer;

    [ObservableProperty]
    private bool _engineRunning;

    [ObservableProperty]
    private int _globalSeqCount;

    [ObservableProperty]
    private string _hitlMode = "YOLO";

    [ObservableProperty]
    private string _version = "v0.1.0 - Alpha";
}
