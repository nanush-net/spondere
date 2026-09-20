using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types;

namespace Spondere.Client;

// D-CS-042: pool validator for spondere.models. Extends PoolValidator,
// overrides GetReferenceId + GetFunctionalRepresentation.
public sealed class ModelPoolValidator : PoolValidator
{
    public override string PoolName => "spondere.models";

    protected override string GetReferenceId(object reference) =>
        ((ModelRef)reference).ModelId;

    public override FunctionalRepresentation GetFunctionalRepresentation(object resolvedValue)
    {
        ModelRef model = (ModelRef)resolvedValue;
        return new FunctionalRepresentation
        {
            Properties = new Dictionary<string, string>
            {
                ["model_id"] = model.ModelId,
                ["pool"] = model.Pool
            }
        };
    }
}
