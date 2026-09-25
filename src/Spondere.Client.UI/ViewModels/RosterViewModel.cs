using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Spondere.Client.UI.Layout;

namespace Spondere.Client.UI.ViewModels;

public partial class RosterViewModel : ObservableObject
{
    public ObservableCollection<InstanceViewModel> Instances { get; } = [];

    public RosterViewModel()
    {
        // placeholder - demo data matching the mockup
        Instances.Add(new InstanceViewModel
        {
            Name = "Doc Writer",
            IsRunning = true,
            IsExpanded = true,
            Streams =
            {
                new StreamViewModel { Name = "Draft chapter 4", Status = StreamStatus.Running, IsActive = true },
                new StreamViewModel { Name = "Review pass", Status = StreamStatus.Idle, IsActive = false }
            }
        });

        Instances.Add(new InstanceViewModel
        {
            Name = "Code Reviewer",
            IsRunning = false,
            IsExpanded = false
        });

        Instances.Add(new InstanceViewModel
        {
            Name = "Research Scout",
            IsRunning = true,
            IsExpanded = false
        });
    }
}