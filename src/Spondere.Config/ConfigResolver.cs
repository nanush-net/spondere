using System.Text.Json;
using Spondere.Abstractions.Types;
using Spondere.Core.Config;

namespace Spondere.Config;

/// <summary>Resolves a graph's config-surfaced inputs to the values a run uses.</summary>
/// <remarks>
/// Two chains, one per config source.
/// A free-form input resolves through the profile value first, then the graph default. When neither exists,
/// a required input reports an issue and an optional input is absent from the resolved config.
/// A pool input resolves by validating the profile reference against the pool. A valid reference resolves to
/// the validator's resolved value; an invalid reference, a missing pool context, or a missing validator
/// reports an issue. A pool type always requires a value.
/// The node's own default is not part of either chain: it is the node's internal fallback, applied when the
/// node reads an input that did not resolve.
/// A profile value is a CLR object when the profile was built in code, and a JSON element when the profile
/// was deserialized. A JSON element is materialized to the input's CLR type before validation or return.
/// </remarks>
internal sealed class ConfigResolver : IConfigResolver
{
    private readonly TypeRegistry _typeRegistry;

    public ConfigResolver(TypeRegistry typeRegistry)
    {
        _typeRegistry = typeRegistry;
    }

    /// <summary>Resolves every config-surfaced input of a graph.</summary>
    /// <param name="surface">The graph's config surface.</param>
    /// <param name="profile">The profile holding the authored values.</param>
    /// <param name="poolContext">The pool entries to validate against, or null when the graph has no pool input.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>The resolved config and every issue raised. Never null.</returns>
    public async Task<ResolutionResult> ResolveAsync(
        ConfigSurface surface,
        Profile profile,
        PoolContext? poolContext,
        CancellationToken cancellationToken)
    {
        Dictionary<string, object> resolved = [];
        List<ConfigIssue> issues = [];

        foreach (ConfigInput input in surface.Inputs)
        {
            if (profile.Values.TryGetValue(input.Key, out ConfigEntry? entry))
            {
                object value = MaterializeValue(entry.Value, input.TypeDefinition.ClrType);

                if (entry.Source == ConfigSource.FreeForm)
                    ResolveFreeForm(input, value, resolved);
                else
                    await ResolvePoolAsync(input, value, poolContext, resolved, issues, cancellationToken);
            }
            else
            {
                ResolveWithoutProfileEntry(input, resolved, issues);
            }
        }

        return new ResolutionResult(new ResolvedConfig(resolved), issues);
    }

    private static readonly JsonSerializerOptions s_wireOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    /// <summary>Materializes a profile value to the input's CLR type.</summary>
    /// <remarks>A value that is already the target type is returned unchanged.</remarks>
    /// <param name="value">The profile value.</param>
    /// <param name="clrType">The CLR type to materialize to.</param>
    /// <returns>The materialized value. Never null.</returns>
    private static object MaterializeValue(object value, Type clrType)
    {
        if (value is JsonElement element)
            return JsonSerializer.Deserialize(element.GetRawText(), clrType, s_wireOptions)!;

        return value;
    }

    private static void ResolveFreeForm(
        ConfigInput input,
        object value,
        Dictionary<string, object> resolved)
    {
        resolved[input.Key] = value;
    }

    /// <summary>Resolves an input that has no profile entry.</summary>
    /// <remarks>
    /// The graph default resolves the input when one exists. Otherwise a required input reports an issue, and
    /// an optional input stays absent from the resolved config so the node's own default applies.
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
            object value = JsonSerializer.Deserialize(graphDefault, input.TypeDefinition.ClrType, s_wireOptions)!;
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

    /// <summary>Resolves a pool input by validating its reference against the pool.</summary>
    /// <param name="input">The input to resolve.</param>
    /// <param name="value">The profile reference, materialized to the input's CLR type.</param>
    /// <param name="poolContext">The pool entries to validate against, or null.</param>
    /// <param name="resolved">The resolved values collected so far.</param>
    /// <param name="issues">The issues collected so far.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    private async Task ResolvePoolAsync(
        ConfigInput input,
        object value,
        PoolContext? poolContext,
        Dictionary<string, object> resolved,
        List<ConfigIssue> issues,
        CancellationToken cancellationToken)
    {
        if (poolContext is null)
        {
            issues.Add(new ConfigIssue(
                input.Key,
                "missing-pool-context",
                $"Pool data for '{input.TypeDefinition.PoolName}' is not available. Ensure the pool is loaded before running the graph."));
            return;
        }

        ITypeValidator? validator = _typeRegistry.ResolveValidator(input.TypeDefinition.PoolName!);
        if (validator is null)
        {
            issues.Add(new ConfigIssue(
                input.Key,
                "no-pool-validator",
                $"No validator registered for pool '{input.TypeDefinition.PoolName}'. Install the type provider that registers this pool."));
            return;
        }

        PoolValidationResult result = await validator.ValidateAsync(value, poolContext, cancellationToken);
        if (result.IsValid)
            resolved[input.Key] = result.ResolvedValue!;
        else
            issues.Add(new ConfigIssue(input.Key, "pool-validation-failed", result.Error!));
    }
}
