namespace Spondere.Abstractions.Inference;

// Pool-qualified model reference. Two pool types:
// local/<model-id> -> client dispatches directly to localhost endpoint.
// server/<model-id> -> client dispatches through Spondere server.
// Shaped as a system resource type; will carry ITypeDefinition in Checkpoint 2.
public sealed record ModelRef
{
    public required string Pool { get; init; }

    public required string ModelId { get; init; }

    public override string ToString() => $"{Pool}/{ModelId}";

    public static ModelRef Parse(string value)
    {
        string[] parts = value.Split('/');
        if (parts.Length != 2)
            throw new ArgumentException($"Invalid model reference '{value}'. Expected format: pool/model-id.");

        return new() { Pool = parts[0], ModelId = parts[1] };
    }
}