using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Server;
using Spondere.Abstractions.Types;
using Spondere.Client.Auth;
using Spondere.Client.Config;
using Spondere.Client.Services;
using Spondere.Client.Services.Config;
using Spondere.Core.Config;
using Spondere.Core.Persistence;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for an instance's config: the config surface and the profile it edits.</summary>
[Authorize]
public sealed class ConfigHub : Hub
{
    private readonly ConfigService _configService;
    private readonly AuthService _auth;
    private readonly UserDirectoryClient _directory;
    private readonly ILogger<ConfigHub> _logger;

    public ConfigHub(ConfigService configService, AuthService auth, UserDirectoryClient directory, ILogger<ConfigHub> logger)
    {
        _configService = configService;
        _auth = auth;
        _directory = directory;
        _logger = logger;
    }

    /// <summary>Gets an archetype's config surface.</summary>
    public async Task<ConfigSurfaceDto> GetConfigSurface(string archetypeId)
    {
        ConfigSurfaceExtractionResult result = await _configService.GetArchetypeConfigSurfaceAsync(archetypeId, Context.ConnectionAborted);
        return ToConfigSurfaceDto(result);
    }

    /// <summary>Maps a config surface extraction onto its wire type.</summary>
    /// <param name="result">The extraction to map.</param>
    /// <returns>The wire surface. Never null.</returns>
    private static ConfigSurfaceDto ToConfigSurfaceDto(ConfigSurfaceExtractionResult result) => new(
        result.Surface.Inputs.Select(ToInputDto).ToList(),
        result.Issues);

    /// <summary>Maps one config-surfaced input onto its wire type.</summary>
    /// <param name="input">The input to map.</param>
    /// <returns>The wire input. Never null.</param>
    internal static ConfigInputDto ToInputDto(ConfigInput input) => new(
        input.Key,
        input.NodeId,
        input.NodeDisplayName,
        input.InputName,
        input.TypeName,
        ToTypeDefinitionDto(input.GraphTypeDefinition),
        input.Required,
        input.NodeDefaultValue,
        input.GraphDefaultValue,
        input.FixedValue,
        input.ControlBinding is null
            ? null
            : new ControlBindingClaimDto(
                input.ControlBinding.ProjectionId,
                input.ControlBinding.ControlId));

    /// <summary>Maps a type definition onto its wire type.</summary>
    /// <remarks>
    /// A declared field's name is converted to its storage key here, with the policy the serializer that stores
    /// the value uses. The browser keys its writes with that key, so deriving it anywhere else would be a second
    /// statement of the naming rule.
    /// </remarks>
    /// <param name="definition">The type definition to map.</param>
    /// <returns>The wire type. Never null.</returns>
    internal static TypeDefinitionDto ToTypeDefinitionDto(GraphTypeDefinition definition) => new(
        definition.SupportsPool,
        definition.SupportsEmbedded,
        definition.IsGraphOnly,
        definition.Fields
            .Select(field => new EmbeddedFieldDto(ToStorageKey(field.Name), field.Widget.ToString(), field.Optional, field.SelectOptions))
            .ToList());

    /// <summary>Converts a declared member name to the key its value is stored under.</summary>
    /// <param name="memberName">The member name as declared on the type's record.</param>
    /// <returns>The storage key. Never null.</returns>
    private static string ToStorageKey(string memberName) =>
        SpondereJson.Options.PropertyNamingPolicy?.ConvertName(memberName) ?? memberName;

    /// <summary>Updates an instance's profile.</summary>
    /// <remarks>The profile is persisted whether or not validation passes; the result's success flag reflects validity, not persistence.</remarks>
    public async Task<UpdateProfileResult> UpdateInstanceProfile(string instanceId, Profile profile)
    {
        InstanceProfileOutcome outcome = await _configService.UpdateInstanceProfileAsync(instanceId, profile, Context.ConnectionAborted);
        InstanceView? view = null;
        if (outcome.Instance is not null)
        {
            IReadOnlyDictionary<string, string> ownerNames = await OwnerNameResolution.ResolveAsync(
                _directory, [outcome.Instance.OwnerId], _logger, Context.ConnectionAborted);
            view = InstanceViewMapper.From(outcome.Instance, ViewerContext.From(_auth), ownerNames);
        }
        return new UpdateProfileResult(outcome.Success, view, outcome.Issues);
    }

    /// <summary>Validates an instance's stored profile.</summary>
    public Task<IReadOnlyList<ConfigIssue>> ValidateInstanceProfile(string instanceId)
        => _configService.ValidateInstanceProfileAsync(instanceId, Context.ConnectionAborted);
}
