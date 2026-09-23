using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spondere.Client.UI.ViewModels;

namespace Spondere.Client.UI.Composition;

// DI composition root - the one place that wires concrete services.
// Grows per step as runtime, projection, and store services come online.
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSpondereServices(this IServiceCollection services)
    {
        services.AddLogging(builder => builder.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
        }));

        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<RosterViewModel>();
        services.AddSingleton<StatusBarViewModel>();

        return services;
    }
}
