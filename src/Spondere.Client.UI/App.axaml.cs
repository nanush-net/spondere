using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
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
        ServiceCollection services = new();
        services.AddSpondereServices();
        _provider = services.BuildServiceProvider();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
            desktop.MainWindow = new MainWindow
            {
                DataContext = _provider.GetRequiredService<MainWindowViewModel>()
            };
            desktop.ShutdownRequested += (_, _) => _provider?.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}