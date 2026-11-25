using System.Text.Json;
using System.Text.Json.Serialization;
using Spondere.Abstractions.Types;
using Spondere.Client.Services.Pools;
using Spondere.Core.Config;

namespace Spondere.Client.Config;

/// <summary>Resolves a graph's config-surfaced inputs to the values a run uses.</summary>
/// <remarks>
/// The chain runs profile value, then graph value, then node default. A level that sets a value shadows every
/// level below it, and a level that sets none inherits from the one below.
/// Two paths, one per config source.
/// An embedded input resolves through the profile value first, then the graph default, then the node default.
/// When none exists, a required input reports an issue and an optional input is absent from the resolved
/// config.
/// A pool input resolves by validating the profile reference against the pool entries. A valid reference
/// resolves to the validator's resolved value; an invalid reference or a missing validator reports an issue.
/// A pool type always requires a value.
/// A fixed input resolves from its graph value alone: the profile is never consulted for its key, so no
/// instance value and no stream override can displace the author's pin.
/// An input a projection input control claims resolves to nothing: the control fires its node directly, so the
/// input takes no profile value and needs no pool.
/// A profile value is a CLR object when the profile was built in code, and a JSON element when the profile
/// was deserialized. A JSON element is deserialized to the input's CLR type before validation or return.
/// </remarks>
internal sealed class ConfigValuesResolver
{
    private readonly GraphTypeRegistry _graphTypeRegistry;
    private readonly PoolService _poolService;

    public ConfigValuesResolver(GraphTypeRegistry graphTypeRegistry, PoolService poolService)
    {
        _graphTypeRegistry = graphTypeRegistry;
        _poolService = poolService;
    }

    /// <summary>Resolves every config-surfaced input of a graph.</summary>
    /// <param name="surface">The graph's config surface.</param>
    /// <param name="profile">The profile holding the authored values.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>The resolved config values and every issue raised. Never null.</returns>
    public async Task<ConfigValuesResult> ResolveAsync(
        ConfigSurface surface,
        Profile profile,
        CancellationToken cancellationToken)
    {
        Dictionary<string, object> resolved = [];
        List<ConfigIssue> issues = [];

        foreach (ConfigInput input in surface.Inputs)
        {
            // A claimed input is never configured: the control fires the node directly,
            // so there is no value to resolve and nothing to report.
            if (input.ControlBinding is not null)
                continue;

            if (input.FixedValue)
            {
                ResolveFixed(input, resolved, issues);
                continue;
            }

            if (profile.Values.TryGetValue(input.Key, out ConfigEntry? entry))
            {
                object? graphValue = DeserializeToInputType(entry.Value, input.GraphTypeDefinition.ClrType);

                // A profile entry can name a source without carrying a value yet,
                // as a pool reference does before an entry is picked. The level
                // has then set nothing, so it resolves as if it held no entry.
                if (graphValue is null)
                {
                    ResolveWithoutProfileEntry(input, resolved, issues);
                    continue;
                }

                if (entry.Source == ConfigSource.Embedded)
                    ResolveEmbedded(input, graphValue, resolved);
                else
                    await ResolvePoolAsync(input, graphValue, resolved, issues, cancellationToken);
            }
            else
            {
                ResolveWithoutProfileEntry(input, resolved, issues);
            }
        }

        return new ConfigValuesResult(new ConfigValues(resolved), issues);
    }

    private static readonly JsonSerializerOptions s_wireOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Deserializes a profile entry's stored value to the input's graph type.</summary>
    /// <remarks>
    /// A profile entry stores JSON. This turns it into an instance of the input's CLR type, which for a pool
    /// input is the reference: the graph type carrying the pool entry id and nothing else. A value that is
    /// already the target type is returned unchanged, and a JSON null deserializes to null, which the caller
    /// treats as no value.
    /// </remarks>
    /// <param name="storedValue">The profile entry's stored value.</param>
    /// <param name="inputType">The input's graph type to deserialize to.</param>
    /// <returns>The input-typed value, or null when the stored value is a JSON null.</returns>
    private static object? DeserializeToInputType(object storedValue, Type inputType)
    {
        if (storedValue is JsonElement element)
        {
            return element.ValueKind == JsonValueKind.Null
                ? null
                : JsonSerializer.Deserialize(element.GetRawText(), inputType, s_wireOptions);
        }

        return storedValue;
    }

    /// <summary>Resolves an embedded input from its graph value.</summary>
    /// <param name="input">The input to resolve.</param>
    /// <param name="graphValue">The profile value, deserialized to the input's graph type.</param>
    /// <param name="resolved">The resolved values collected so far.</param>
    private static void ResolveEmbedded(
        ConfigInput input,
        object graphValue,
        Dictionary<string, object> resolved)
    {
        resolved[input.Key] = graphValue;
    }

    /// <summary>Resolves a fixed input from its graph value.</summary>
    /// <remarks>
    /// A fixed input's value is the author's pin, so the profile is not consulted. The extractor emits a fixed
    /// input only when the author set a value, so the graph value is present; a missing one still reports
    /// rather than resolving silently.
    /// </remarks>
    /// <param name="input">The input to resolve.</param>
    /// <param name="resolved">The resolved values collected so far.</param>
    /// <param name="issues">The issues collected so far.</param>
    private static void ResolveFixed(
        ConfigInput input,
        Dictionary<string, object> resolved,
        List<ConfigIssue> issues)
    {
        if (input.GraphDefaultValue is JsonElement fixedValue)
        {
            object value = JsonSerializer.Deserialize(fixedValue, input.GraphTypeDefinition.ClrType, s_wireOptions)!;
            resolved[input.Key] = value;
            return;
        }

        issues.Add(new ConfigIssue(
            input.Key,
            "missing-fixed-value",
            $"Input '{input.Key}' is fixed, but the node carries no value for it. Set a value on the input in the graph, or surface it."));
    }

    /// <summary>Resolves an input that has no profile entry.</summary>
    /// <remarks>
    /// The graph default resolves the input when one exists, then the node default. Otherwise a required input
    /// reports an issue, and an optional input stays absent from the resolved config values so the node's own
    /// fallback applies.
    /// </remarks>
    /// <param name="input">The input to resolve.</param>
    /// <param name="resolved">The resolved values collected so far.</param>
    /// <param name="issues">The issues collected so far.</param>
    private static void ResolveWithoutProfileEntry(
        ConfigInput input,
        Dictionary<string, object> resolved,
        List<ConfigIssue> issues)
    {
        if (input.GraphDefaultValue is JsonElement graphDefault)
        {
            object value = JsonSerializer.Deserialize(graphDefault, input.GraphTypeDefinition.ClrType, s_wireOptions)!;
            resolved[input.Key] = value;
            return;
        }

        if (input.NodeDefaultValue is JsonElement nodeDefault)
        {
            object value = JsonSerializer.Deserialize(nodeDefault, input.GraphTypeDefinition.ClrType, s_wireOptions)!;
            resolved[input.Key] = value;
            return;
        }

        if (input.Required)
        {
            issues.Add(new ConfigIssue(
                input.Key,
                "missing-required-value",
                $"Required input '{input.Key}' was not resolved. Config validation should have caught this; ensure Validate runs before Resolve."));
        }
    }

    /// <summary>Resolves a pool input by validating its reference against the pool entries.</summary>
    /// <param name="input">The input to resolve.</param>
    /// <param name="reference">The profile's reference: the graph type carrying the pool entry id and every pool-derived member empty.</param>
    /// <param name="resolved">The resolved values collected so far.</param>
    /// <param name="issues">The issues collected so far.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    private async Task ResolvePoolAsync(
        ConfigInput input,
        object reference,
        Dictionary<string, object> resolved,
        List<ConfigIssue> issues,
        CancellationToken cancellationToken)
    {
        string typeName = input.GraphTypeDefinition.TypeName;
        IPoolTypeDefinition? poolTypeDefinition = _graphTypeRegistry.ResolvePoolTypeDefinition(typeName);
        if (poolTypeDefinition is null)
        {
            issues.Add(new ConfigIssue(
                input.Key,
                "no-pool-definition",
                $"No pool definition registered for type '{typeName}'. Install the type provider that defines this pool."));
            return;
        }

        string? referenceId = reference is IPoolReference poolReference ? poolReference.PoolEntryId : null;

        if (PoolReferenceId.ScopeOf(referenceId) is not { } scope)
        {
            issues.Add(new ConfigIssue(
                input.Key,
                "unqualified-pool-reference",
                $"Reference '{referenceId}' names no scope. Expected 'local/<entry-id>' or 'server/<entry-id>'; pick the entry again from the pool list."));
            return;
        }

        IReadOnlyList<PoolEntry> entries = await _poolService.GetEntriesAsync(
            typeName, scope, cancellationToken);

        PoolResolutionContext context = new(typeName, scope, entries, _poolService.GetEntriesAsync);

        PoolValidationResult result = await poolTypeDefinition.ValidateAsync(
            reference, context, cancellationToken);

        if (result.IsValid)
            resolved[input.Key] = result.ResolvedValue!;
        else
            issues.Add(new ConfigIssue(input.Key, "pool-validation-failed", result.Error!));
    }
}
