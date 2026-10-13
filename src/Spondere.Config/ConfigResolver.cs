using System.Text.Json;
using Spondere.Abstractions.Types;
using Spondere.Core.Config;

namespace Spondere.Config;

// Config resolver implementation. Two chains per ConfigInput:
// - Free-form (ConfigEntry.Source == FreeForm):
//     1. Profile value (CLR object, used directly)
//     2. Graph default (JsonElement, deserialized to ClrType)
//     3. Neither: if Required, issue; if not, absent from ResolvedConfig
// - Pool (ConfigEntry.Source == Pool):
//     1. Profile reference -> ITypeValidator.ValidateAsync(poolContext)
//     2. Valid: resolved value is the reference itself
//     3. Invalid: resolution issue
//     4. No profile entry: issue (pool types always Required, D-GE-019)
// Node default is NOT in the chain - it is node-internal fallback (D-GE-058).
//
// ConfigEntry.Value is object. When the profile is built in code, the value
// is the CLR object. When the profile is deserialized from JSON (e.g. after
// a Store<T> round-trip), the value is a JsonElement. The resolver
// materializes JsonElement values to the target ClrType from
// ConfigInput.TypeDefinition before passing them to validators or
// returning them as resolved values.
internal sealed class ConfigResolver : IConfigResolver
{
    private readonly TypeRegistry _typeRegistry;

    public ConfigResolver(TypeRegistry typeRegistry)
    {
        _typeRegistry = typeRegistry;
    }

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

    // If the value is a JsonElement (from JSON deserialization after a
    // Store<T> round-trip), deserialize it to the target CLR type using
    // snake_case wire options. If it is already the target type (built
    // in code), return as-is.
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

        // Not Required and no graph default: input is absent from resolved config.
        // The node handles its own fallback via INode.Defaults (D-GE-058).
    }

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