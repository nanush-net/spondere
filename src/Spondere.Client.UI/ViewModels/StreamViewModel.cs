using CommunityToolkit.Mvvm.ComponentModel;
using Spondere.Client.UI.Layout;

namespace Spondere.Client.UI.ViewModels;

public partial class StreamViewModel : ObservableObject
{
    // The real server-minted EventStream.Id.
    [ObservableProperty]
    private string _id = "";

    // The instance this stream belongs to (EventStream.InstanceRef).
    [ObservableProperty]
    private string _instanceRef = "";

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private StreamStatus _status = StreamStatus.Idle;

    [ObservableProperty]
    private bool _isActive;
}