using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spondere.Client.Configuration;
using Spondere.Client.Services;
using Spondere.Client.UI.ViewModels;

namespace Spondere.Client.UI.Composition;

// DI composition root - the one place that wires concrete services.
// Grows per step as runtime, projection, and store services come online.
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSpondereServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddLogging(builder => builder.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
        }));

        ClientSettings clientSettings = configuration.GetSection("Client").Get<ClientSettings>()
            ?? new ClientSettings();

        services.AddSpondereClient(clientSettings);

        services.AddSingleton<RosterViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<StatusBarViewModel>();

        return services;
    }
}