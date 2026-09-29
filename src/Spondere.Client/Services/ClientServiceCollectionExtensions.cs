using System.Net.Http;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Spondere.Client.Configuration;
using Spondere.Client.Server;
using Spondere.Core.Config;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services;

// Client-side DI registration. Lives in Spondere.Client because the transport
// and remote stores are internal to this assembly - the UI composes through
// this extension and never sees them.
public static class ClientServiceCollectionExtensions
{
    public static IServiceCollection AddSpondereClient(this IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(settings);
        services.AddSingleton(_ =>
        {
            ServerTransport transport = new(
                new HttpClient { BaseAddress = new Uri(settings.ServerUrl) },
                settings.UserId);

            IEntityStore<Archetype> archetypes = new RemoteEntityStore<Archetype>(transport, "archetypes", a => a.Id);
            IEntityStore<Instance> instances = new RemoteEntityStore<Instance>(transport, "instances", i => i.Id);
            IEntityStore<Promoted> promoted = new RemoteEntityStore<Promoted>(transport, "promoted", p => p.Id);
            RemoteEventStreamService eventStreamService = new(transport);

            return new EntityCreationService(archetypes, instances, promoted, eventStreamService, settings.UserId);
        });

        return services;
    }
}