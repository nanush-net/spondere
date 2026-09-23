using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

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
                new StreamViewModel { Name = "Draft chapter 4", IsRunning = true, IsActive = true },
                new StreamViewModel { Name = "Review pass", IsRunning = false, IsActive = false }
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