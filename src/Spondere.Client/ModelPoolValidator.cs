using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client;

/// <summary>Validates a model reference against the model pool.</summary>
/// <remarks>The reference's model id is the match key against a pool entry.</remarks>
public sealed class ModelPoolValidator : PoolValidator
{
    /// <summary>The pool the validator validates against.</summary>
    public override string PoolName => "spondere.models";

    private const string ProviderModelIdKey = "provider_model_id";

    /// <summary>Reads the model id from a reference.</summary>
    /// <param name="reference">The reference to read.</param>
    /// <returns>The model id to match on.</returns>
    protected override string GetReferenceId(object reference) =>
        ((ModelRef)reference).ModelId;

    /// <summary>Attaches the provider's model name to a matched reference.</summary>
    /// <remarks>
    /// The provider's model name comes from the matched entry's properties and falls back to the entry's id
    /// when absent.
    /// </remarks>
    /// <param name="reference">The validated reference.</param>
    /// <param name="entry">The entry the reference matched.</param>
    /// <returns>The reference with its provider model name set. Never null.</returns>
    protected override object ResolveValue(object reference, PoolEntry entry)
    {
        ModelRef model = (ModelRef)reference;
        return model with
        {
            ProviderModelId = entry.Properties?.GetValueOrDefault(ProviderModelIdKey) ?? entry.Id
        };
    }

    /// <summary>Produces the functional identity of a resolved model reference.</summary>
    /// <param name="resolvedValue">The value returned by validation.</param>
    /// <returns>A representation holding the model id, the pool, and the provider's model name. Never null.</returns>
    public override FunctionalRepresentation GetFunctionalRepresentation(object resolvedValue)
    {
        ModelRef model = (ModelRef)resolvedValue;
        return new FunctionalRepresentation
        {
            Properties = new Dictionary<string, string>
            {
                ["model_id"] = model.ModelId,
                ["pool"] = model.Pool,
                ["provider_model_id"] = model.ProviderModelId
            }
        };
    }
}
