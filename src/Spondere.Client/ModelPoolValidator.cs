using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client;

// D-CS-042: pool validator for spondere.models. Extends PoolValidator,
// overrides GetReferenceId + GetFunctionalRepresentation.
public sealed class ModelPoolValidator : PoolValidator
{
    public override string PoolName => "spondere.models";

    private const string ProviderModelIdKey = "provider_model_id";

    protected override string GetReferenceId(object reference) =>
        ((ModelRef)reference).ModelId;

    // The provider model name the endpoint expects. Carried on the matched
    // entry's properties; falls back to the Spondere id when absent.
    protected override object ResolveValue(object reference, PoolEntry entry)
    {
        ModelRef model = (ModelRef)reference;
        return model with
        {
            ProviderModelId = entry.Properties?.GetValueOrDefault(ProviderModelIdKey) ?? entry.Id
        };
    }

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
