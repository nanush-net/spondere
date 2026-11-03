using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Services;
using Spondere.Client.Services.Config;
using Spondere.Core.Config;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for an instance's config: the config surface and the profile it edits.</summary>
[Authorize]
public sealed class ConfigHub : Hub
{
    private readonly ConfigService _configService;

    public ConfigHub(ConfigService configService)
    {
        _configService = configService;
    }

    /// <summary>Gets an archetype's config surface.</summary>
    public Task<ConfigSurfaceDto> GetConfigSurface(string archetypeId)
        => _configService.GetConfigSurfaceAsync(archetypeId, Context.ConnectionAborted);

    /// <summary>Updates an instance's profile.</summary>
    /// <remarks>The profile is persisted whether or not validation passes; the result's success flag reflects validity, not persistence.</remarks>
    public Task<UpdateProfileResult> UpdateInstanceProfile(string instanceId, Profile profile)
        => _configService.UpdateInstanceProfileAsync(instanceId, profile, Context.ConnectionAborted);

    /// <summary>Validates an instance's stored profile.</summary>
    public Task<IReadOnlyList<ConfigIssueDto>> ValidateInstanceProfile(string instanceId)
        => _configService.ValidateInstanceProfileAsync(instanceId, Context.ConnectionAborted);
}
