namespace Spondere.Abstractions.Types.Resources;

// Pool-qualified model reference. Two pool types:
// local/<model-id> -> client dispatches directly to localhost endpoint.
// server/<model-id> -> client dispatches through Spondere server.
// Shaped as a system resource type; will carry ITypeDefinition in Checkpoint 2.
public sealed record ModelRef : IGraphType
{
    public required string Pool { get; init; }

    public required string ModelId { get; init; }

    // Resolution-populated provider binding. The profile carries intent only
    // (Pool + ModelId); the pool validator fills this from the matched entry.
    // Null in the profile.
    public string ProviderModelId { get; init; } = "";

    public static TypeDefinition TypeDefinition =>
        new()
        {
            TypeName = "Spondere.ModelRef",
            ClrType = typeof(ModelRef),
            Surfacing = Surfacing.Auto,
            SupportsPool = true,
            SupportsFreeForm = false,
            PoolName = "spondere.models"
        };

    public override string ToString() => $"{Pool}/{ModelId}";

    public static ModelRef Parse(string value)
    {
        string[] parts = value.Split('/');
        if (parts.Length != 2)
            throw new ArgumentException($"Invalid model reference '{value}'. Expected format: pool/model-id.");

        return new() { Pool = parts[0], ModelId = parts[1] };
    }
}
