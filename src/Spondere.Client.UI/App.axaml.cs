using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Spondere.Client.UI.Composition;
using Spondere.Client.UI.ViewModels;
using Spondere.Client.UI.Views;

namespace Spondere.Client.UI;

public class App : Application
{
    private ServiceProvider? _provider;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();

        ServiceCollection services = new();
        services.AddSpondereServices(configuration);
        _provider = services.BuildServiceProvider();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
            desktop.MainWindow = new MainWindow
            {
                DataContext = _provider.GetRequiredService<MainWindowViewModel>()
            };
            desktop.ShutdownRequested += (_, _) => _provider?.Dispose();

            // Fire-and-forget roster load. The window appears immediately;
            // the roster populates once the server responds.
            RosterViewModel roster = _provider.GetRequiredService<RosterViewModel>();
            _ = LoadRosterAsync(roster);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task LoadRosterAsync(RosterViewModel roster)
    {
        try
        {
            await roster.LoadAsync(CancellationToken.None);
        }
        catch
        {
            // RosterViewModel.LoadAsync already logs internally.
            // Swallow here so the fire-and-forget doesn't surface as unhandled.
        }
    }
}