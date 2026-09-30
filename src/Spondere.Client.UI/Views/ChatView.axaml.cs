using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Threading;
using Spondere.Client.UI.ViewModels;

namespace Spondere.Client.UI.Views;

public partial class ChatView : UserControl
{
    private ProjectionViewModel? _subscribedVm;

    public ChatView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    // Auto-scroll to the bottom when a new message arrives. Moves the
    // subscription with the data context so the previous VM is not held.
    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedVm is not null)
        {
            _subscribedVm.Messages.CollectionChanged -= OnMessagesChanged;
            _subscribedVm = null;
        }

        if (DataContext is ProjectionViewModel vm)
        {
            vm.Messages.CollectionChanged += OnMessagesChanged;
            _subscribedVm = vm;
        }
    }

    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add)
            return;

        // Post to let the ItemsControl lay out the new item before scrolling.
        Dispatcher.UIThread.Post(() => MessageScroller.ScrollToEnd());
    }
}
