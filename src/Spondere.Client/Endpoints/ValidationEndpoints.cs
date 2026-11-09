using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Client.Engine.Validation;
using Spondere.Client.Hubs;
using Spondere.Client.Projections;
using Spondere.Client.Services.Config;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Pools;
using Spondere.Client.Config;
using Spondere.Client.Registries;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Endpoints;

/// <summary>
/// The validation API: read-only HTTP routes over the engine's validation chains.
/// </summary>
/// <remarks>
/// The routes validate hand-written or stored archetypes and instances and never import, write, or
/// execute. No session is required: the routes read registries and stores and return a report, and the
/// loopback listener is the containment. Bodies and responses use the storage JSON format, so an exported
/// entity validates unchanged and a minimal body may omit the fields validation does not read.
/// </remarks>
internal static class ValidationEndpoints
{
    /// <summary>Maps the validation API's routes.</summary>
    internal static void MapValidationEndpoints(this WebApplication app)
    {
        ILogger logger = app.Logger;

        // Hand-written archetype: the body is the archetype file in the storage format.
        app.MapPost("/validation/archetype", async (
            HttpRequest request,
            NodeRegistry nodeRegistry,
            GraphTypeRegistry graphTypeRegistry,
            ProjectionDefinitionRegistry projectionDefinitionRegistry,
            CancellationToken cancellationToken) =>
        {
            (Archetype? archetype, string? error) = await ReadJsonAsync<Archetype>(request, cancellationToken);
            if (archetype is null)
                return BadRequest(error!);

            if (archetype.Graph is null)
                return BadRequest("The body carries no graph, so it is not a complete archetype.");

            return Results.Json(
                ValidateArchetype(archetype, nodeRegistry, graphTypeRegistry, projectionDefinitionRegistry),
                SpondereJson.Options);
        });

        // Imported archetype by id.
        app.MapGet("/validation/archetype/{id}", async (
            string id,
            EntityService entityService,
            NodeRegistry nodeRegistry,
            GraphTypeRegistry graphTypeRegistry,
            ProjectionDefinitionRegistry projectionDefinitionRegistry,
            CancellationToken cancellationToken) =>
            await GuardedRemoteAsync(logger, async () =>
            {
                Archetype? archetype = await entityService.GetArchetypeAsync(id, cancellationToken);
                if (archetype is null)
                    return Results.Json(
                        new ApiErrorResponse($"No archetype '{id}' exists in the entity store."),
                        SpondereJson.Options,
                        statusCode: StatusCodes.Status404NotFound);

                return Results.Json(
                    ValidateArchetype(archetype, nodeRegistry, graphTypeRegistry, projectionDefinitionRegistry),
                    SpondereJson.Options);
            }));

        // Hand-written instance. The body is either a bare instance, whose archetype_ref names an archetype
        // in the entity store, or a bundle of instance and archetype, for a pair where neither is imported.
        app.MapPost("/validation/instance", async (
            HttpRequest request,
            EntityService entityService,
            NodeRegistry nodeRegistry,
            GraphTypeRegistry graphTypeRegistry,
            ProjectionDefinitionRegistry projectionDefinitionRegistry,
            PoolService poolService,
            CancellationToken cancellationToken) =>
        {
            JsonDocument document;
            try
            {
                document = await JsonDocument.ParseAsync(request.Body, cancellationToken: cancellationToken);
            }
            catch (JsonException ex)
            {
                return BadRequest($"The body is not valid JSON: {ex.Message}");
            }

            // The document backs the profile's JSON values, so it is disposed only after the response is built.
            try
            {
                return await ValidateInstanceRequest(
                    document.RootElement,
                    entityService,
                    nodeRegistry,
                    graphTypeRegistry,
                    projectionDefinitionRegistry,
                    poolService,
                    logger,
                    cancellationToken);
            }
            finally
            {
                document.Dispose();
            }
        });

        // Imported instance by id, validated against the archetype its reference names.
        app.MapGet("/validation/instance/{id}", async (
            string id,
            EntityService entityService,
            NodeRegistry nodeRegistry,
            GraphTypeRegistry graphTypeRegistry,
            ProjectionDefinitionRegistry projectionDefinitionRegistry,
            PoolService poolService,
            CancellationToken cancellationToken) =>
            await GuardedRemoteAsync(logger, async () =>
            {
                Instance? instance = await entityService.GetInstanceAsync(id, cancellationToken);
                if (instance is null)
                    return Results.Json(
                        new ApiErrorResponse($"No instance '{id}' exists in the entity store."),
                        SpondereJson.Options,
                        statusCode: StatusCodes.Status404NotFound);

                Archetype? archetype = await entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
                if (archetype is null)
                    return Results.Json(
                        ApiInstanceValidationResult.ReferenceMissing(instance.ArchetypeRef),
                        SpondereJson.Options);

                return Results.Json(
                    await ValidateInstance(
                        archetype,
                        instance.Profile,
                        nodeRegistry,
                        graphTypeRegistry,
                        projectionDefinitionRegistry,
                        poolService,
                        cancellationToken),
                    SpondereJson.Options);
            }));
    }

    /// <summary>Reads an instance validation request and runs the chain, guarding remote reads.</summary>
    /// <remarks>
    /// The body's own shape decides the form. An object with an "instance" key is a bundle: the inline
    /// "archetype" supplies the archetype, and an archetype_ref inside it is ignored. Otherwise the body is
    /// the bare instance, and its archetype_ref must name an archetype in the entity store; a reference that
    /// names nothing is a passed=false outcome with a reference issue, not an error.
    /// </remarks>
    private static async Task<IResult> ValidateInstanceRequest(
        JsonElement root,
        EntityService entityService,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        ProjectionDefinitionRegistry projectionDefinitionRegistry,
        PoolService poolService,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return BadRequest("The body is not a JSON object.");

        Instance? instance;
        Archetype? archetype;

        if (root.TryGetProperty("instance", out JsonElement instanceElement))
        {
            if (!root.TryGetProperty("archetype", out JsonElement archetypeElement)
                || archetypeElement.ValueKind != JsonValueKind.Object)
            {
                return BadRequest("The body bundles an 'instance' but carries no 'archetype' object. Bundle the "
                    + "archetype inline, or post the bare instance form.");
            }

            (instance, string? instanceError) = TryRead<Instance>(instanceElement, "The body's 'instance'");
            if (instance is null)
                return BadRequest(instanceError!);

            (archetype, string? archetypeError) = TryRead<Archetype>(archetypeElement, "The body's 'archetype'");
            if (archetype is null)
                return BadRequest(archetypeError!);

            if (archetype.Graph is null)
                return BadRequest("The body's 'archetype' carries no graph, so it is not a complete archetype.");
        }
        else
        {
            if (root.TryGetProperty("archetype", out _))
            {
                return BadRequest("The body carries an inline 'archetype' but no 'instance'. Bundle them as one "
                    + "object with 'instance' and 'archetype' keys, or post the bare instance form.");
            }

            (instance, string? error) = TryRead<Instance>(root, "The body");
            if (instance is null)
                return BadRequest(error!);

            if (string.IsNullOrEmpty(instance.ArchetypeRef))
                return BadRequest("The instance names no archetype_ref. Include the reference of an imported "
                    + "archetype, or bundle the archetype inline.");

            return await GuardedRemoteAsync(logger, async () =>
            {
                Archetype? archetype = await entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
                if (archetype is null)
                    return Results.Json(
                        ApiInstanceValidationResult.ReferenceMissing(instance.ArchetypeRef),
                        SpondereJson.Options);

                return Results.Json(
                    await ValidateInstance(
                        archetype,
                        instance.Profile,
                        nodeRegistry,
                        graphTypeRegistry,
                        projectionDefinitionRegistry,
                        poolService,
                        cancellationToken),
                    SpondereJson.Options);
            });
        }

        return await GuardedRemoteAsync(logger, async () =>
            Results.Json(
                await ValidateInstance(
                    archetype,
                    instance.Profile,
                    nodeRegistry,
                    graphTypeRegistry,
                    projectionDefinitionRegistry,
                    poolService,
                    cancellationToken),
                SpondereJson.Options));
    }

    /// <summary>Validates an archetype: graph structure first, then the config surface walk.</summary>
    /// <remarks>
    /// The archetype route's whole result and the instance route's first stage. The hash in the result is
    /// computed fresh from the graph, never read from a stored value.
    /// </remarks>
    private static ApiArchetypeValidationResult ValidateArchetype(
        Archetype archetype,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        ProjectionDefinitionRegistry projectionDefinitionRegistry)
    {
        (ValidationResult graph, ConfigSurfaceExtractionResult? surface) =
            ValidateGraphAndSurface(archetype, nodeRegistry, graphTypeRegistry, projectionDefinitionRegistry);

        if (graph.Graph is null)
            return new ApiArchetypeValidationResult(
                false, MapGraphIssues(graph.Report!.Issues), string.Empty, [], null);

        List<ApiValidationIssue> issues = surface!.HasIssues
            ? MapConfigLayerIssues("surface", surface.Issues)
            : [];

        return new ApiArchetypeValidationResult(
            issues.Count == 0,
            issues,
            graph.Graph.GraphHash,
            graph.Graph.BackEdgeKeys,
            SurfaceWire(surface));
    }

    /// <summary>Validates an instance: the archetype chain, then config validation and resolution.</summary>
    /// <remarks>
    /// The same chain a runtime build runs, without stream config overrides: a bare instance carries no
    /// stream. A pass here does not cover a stream's overrides, which can still fail the build.
    /// </remarks>
    private static async Task<ApiInstanceValidationResult> ValidateInstance(
        Archetype archetype,
        Profile? profile,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        ProjectionDefinitionRegistry projectionDefinitionRegistry,
        PoolService poolService,
        CancellationToken cancellationToken)
    {
        // A missing profile is an empty one: the instance carries no config values yet.
        Profile effectiveProfile = profile ?? new Profile(new Dictionary<string, ConfigEntry>());

        (ValidationResult graph, ConfigSurfaceExtractionResult? surface) =
            ValidateGraphAndSurface(archetype, nodeRegistry, graphTypeRegistry, projectionDefinitionRegistry);

        if (graph.Graph is null)
            return new ApiInstanceValidationResult(
                false, MapGraphIssues(graph.Report!.Issues), string.Empty, null, null);

        if (surface!.HasIssues)
            return new ApiInstanceValidationResult(
                false,
                MapConfigLayerIssues("surface", surface.Issues),
                graph.Graph.GraphHash,
                SurfaceWire(surface),
                null);

        ProfileValidationReport report = await new ProfileValidator(poolService)
            .ValidateAsync(surface.Surface, effectiveProfile, cancellationToken);
        if (report.HasIssues)
            return new ApiInstanceValidationResult(
                false,
                MapConfigLayerIssues("config", report.Issues),
                graph.Graph.GraphHash,
                SurfaceWire(surface),
                null);

        ConfigValuesResult configValuesResult = await new ConfigValuesResolver(graphTypeRegistry, poolService)
            .ResolveAsync(surface.Surface, effectiveProfile, cancellationToken);
        if (configValuesResult.HasIssues)
            return new ApiInstanceValidationResult(
                false,
                MapConfigLayerIssues("config", configValuesResult.Issues),
                graph.Graph.GraphHash,
                SurfaceWire(surface),
                null);

        return new ApiInstanceValidationResult(
            true,
            [],
            graph.Graph.GraphHash,
            SurfaceWire(surface),
            ResolvedWire(configValuesResult.ConfigValues));
    }

    /// <summary>Runs graph validation and, when the graph passes, the config surface walk.</summary>
    private static (ValidationResult Graph, ConfigSurfaceExtractionResult? Surface) ValidateGraphAndSurface(
        Archetype archetype,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        ProjectionDefinitionRegistry projectionDefinitionRegistry)
    {
        ValidationResult graph = GraphValidator.Validate(
            archetype.Graph.Nodes ?? [],
            archetype.Graph.Edges ?? [],
            nodeRegistry,
            graphTypeRegistry,
            archetype.Graph.Variables ?? [],
            archetype.Projections,
            archetype.ControlTriggerBindings,
            projectionDefinitionRegistry.GetControlsByProjectionId());

        if (graph.Graph is null)
            return (graph, null);

        ConfigSurfaceExtractionResult surface = ConfigSurfaceExtractor.Extract(
            archetype.Graph,
            nodeRegistry,
            graphTypeRegistry,
            archetype.ControlTriggerBindings,
            projectionDefinitionRegistry.GetControlsByProjectionId(),
            archetype.Projections);

        return (graph, surface);
    }

    /// <summary>Maps a config surface onto the wire.</summary>
    /// <remarks>The DTO's issue list stays empty: the extraction's issues ride in the response envelope, not beside the surface.</remarks>
    private static ConfigSurfaceDto SurfaceWire(ConfigSurfaceExtractionResult configSurfaceExtraction) => new(
        configSurfaceExtraction.Surface.Inputs.Select(ConfigService.ToInputDto).ToList(),
        []);

    /// <summary>Maps graph validation issues onto the wire.</summary>
    private static List<ApiValidationIssue> MapGraphIssues(IReadOnlyList<ValidationIssue> issues) => issues
        .Select(issue => new ApiValidationIssue("graph", issue.Check, issue.Key, issue.Problem, issue.Resolution))
        .ToList();

    /// <summary>Maps keyed config-layer issues onto the wire, named by the layer that raised them.</summary>
    private static List<ApiValidationIssue> MapConfigLayerIssues(string source, IReadOnlyList<ConfigIssue> issues) => issues
        .Select(issue => new ApiValidationIssue(source, issue.IssueType, issue.Key, issue.Message, null))
        .ToList();

    /// <summary>Maps resolved values onto the wire.</summary>
    private static IReadOnlyDictionary<string, JsonElement> ResolvedWire(ConfigValues configValues)
    {
        Dictionary<string, JsonElement> wire = [];
        foreach (KeyValuePair<string, object> entry in configValues.Values)
            wire[entry.Key] = JsonSerializer.SerializeToElement(entry.Value, SpondereJson.Options);

        return wire;
    }

    /// <summary>Runs a body that may reach the server and turns a transport failure into an answerable error.</summary>
    /// <remarks>
    /// Pool reads cross the transport, whose failures are environmental - the server is unreachable or
    /// refuses the request - and are not validation outcomes. An HttpRequestException becomes a 502 carrying
    /// the reason; a cancellation propagates.
    /// </remarks>
    private static async Task<IResult> GuardedRemoteAsync(
        ILogger logger,
        Func<Task<IResult>> body)
    {
        try
        {
            return await body();
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(
                "Validation API: a server-backed read failed: {Message}",
                ex.Message);
            return Results.Json(
                new ApiErrorResponse(
                    "A server-backed read failed during validation: " + ex.Message
                    + ". The server-side data (server-scope pools and stored entities) could not be reached. "
                    + "Confirm the server is running and that a user is signed in to this client. Local pool "
                    + "validation and bundles without server-scope references work without the server."),
                SpondereJson.Options,
                statusCode: StatusCodes.Status502BadGateway);
        }
    }

    /// <summary>A 400 response carrying one message.</summary>
    private static IResult BadRequest(string message) =>
        Results.Json(new ApiErrorResponse(message), SpondereJson.Options, statusCode: StatusCodes.Status400BadRequest);

    /// <summary>Reads a request body and deserializes it in the storage format.</summary>
    /// <returns>The value, or the message for a body that is not one.</returns>
    private static async Task<(T? Value, string? Error)> ReadJsonAsync<T>(
        HttpRequest request,
        CancellationToken cancellationToken)
        where T : class
    {
        string json;
        using (StreamReader reader = new(request.Body))
        {
            json = await reader.ReadToEndAsync(cancellationToken);
        }

        return FromJson<T>(json, "The body");
    }

    /// <summary>Deserializes a JSON element in the storage format.</summary>
    /// <param name="element">The element to read.</param>
    /// <param name="subject">The phrase naming the element in error messages, such as "The body".</param>
    /// <returns>The value, or the message for an element that is not one.</returns>
    private static (T? Value, string? Error) TryRead<T>(JsonElement element, string subject)
        where T : class
    {
        return FromJson<T>(element.GetRawText(), subject);
    }

    /// <summary>Deserializes JSON text in the storage format.</summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="subject">The phrase naming the input in error messages, such as "The body".</param>
    /// <returns>The value, or the message for text that is not one.</returns>
    private static (T? Value, string? Error) FromJson<T>(string json, string subject)
        where T : class
    {
        try
        {
            T? value = JsonSerializer.Deserialize<T>(json, SpondereJson.Options);
            return value is null
                ? (null, $"{subject} is empty or not a valid {typeof(T).Name.ToLowerInvariant()} object.")
                : (value, null);
        }
        catch (JsonException ex)
        {
            return (null, $"{subject} is not a valid {typeof(T).Name.ToLowerInvariant()}: {ex.Message}");
        }
    }
}

/// <summary>The validation API's error body: one message, nothing more.</summary>
internal sealed record ApiErrorResponse(string Error);

/// <summary>One issue on the validation API's wire, from any layer of the chain.</summary>
/// <remarks>
/// <c>Source</c> names the layer that raised the issue: "graph" for structural graph validation, "surface"
/// for config surface extraction, "config" for config validation and resolution, and "reference" for an
/// archetype reference that names nothing in the entity store.
/// </remarks>
internal sealed record ApiValidationIssue(
    string Source,
    string Check,
    string? Key,
    string Problem,
    string? Resolution);

/// <summary>An archetype validation outcome on the wire.</summary>
/// <remarks>
/// A pass carries the hash, the back-edge keys, and the config surface. A failure carries an empty hash and
/// no surface. A pass that extraction gave issues carries the issues and the partial surface it could read.
/// </remarks>
internal sealed record ApiArchetypeValidationResult(
    bool Passed,
    IReadOnlyList<ApiValidationIssue> Issues,
    string GraphHash,
    IReadOnlyList<string> BackEdges,
    ConfigSurfaceDto? ConfigSurface);

/// <summary>An instance validation outcome on the wire.</summary>
/// <remarks>
/// <c>ConfigSurface</c> lists the inputs the archetype exposes; <c>ResolvedConfig</c> maps each surfaced key
/// to its resolved value: the profile's value, else the graph value, else the node default. Both are null
/// when validation failed before they could be produced.
/// </remarks>
internal sealed record ApiInstanceValidationResult(
    bool Passed,
    IReadOnlyList<ApiValidationIssue> Issues,
    string GraphHash,
    ConfigSurfaceDto? ConfigSurface,
    IReadOnlyDictionary<string, JsonElement>? ResolvedConfig)
{
    /// <summary>The outcome for an instance whose archetype reference names nothing in the entity store.</summary>
    /// <param name="archetypeRef">The reference that did not resolve.</param>
    /// <returns>The outcome. Never null.</returns>
    public static ApiInstanceValidationResult ReferenceMissing(string archetypeRef) => new(
        false,
        [new ApiValidationIssue(
            "reference",
            "archetype-not-found",
            archetypeRef,
            $"Archetype '{archetypeRef}' was not found in the entity store.",
            "Import the archetype, or bundle it inline under 'archetype' to validate the instance without importing.")],
        string.Empty,
        null,
        null);
}
