namespace Spondere.Abstractions.Types.Resources;

/// <summary>A model reference qualified by its pool.</summary>
/// <remarks>
/// Two pool forms. A local reference resolves against the localhost endpoint. A server reference resolves
/// through the server.
/// A profile carries intent only: the pool and the model id. Pool validation fills the provider binding
/// from the matched entry.
/// </remarks>
public sealed record ModelRef : IGraphType
{
    /// <summary>The pool the model resolves from.</summary>
    public required string Pool { get; init; }

    /// <summary>The model's id within the pool.</summary>
    public required string ModelId { get; init; }

    /// <summary>The provider's binding for the model.</summary>
    /// <value>Filled by pool validation. Empty in a profile.</value>
    public string ProviderModelId { get; init; } = "";

    /// <summary>The type metadata for the reference.</summary>
    public static TypeDefinition TypeDefinition =>
        new()
        {
            ClrType = typeof(ModelRef),
            Surfacing = Surfacing.Auto,
            SupportsPool = true,
            SupportsFreeForm = false,
            PoolName = "spondere.models"
        };

    /// <summary>Formats the reference as pool and model id.</summary>
    /// <returns>The pool and the model id joined by a slash. Never null.</returns>
    public override string ToString() => $"{Pool}/{ModelId}";

    /// <summary>Parses a reference from its text form.</summary>
    /// <param name="value">Reference text in the form pool/model-id.</param>
    /// <returns>The parsed reference. Never null.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> does not hold exactly one slash separating the pool from the model id.</exception>
    public static ModelRef Parse(string value)
    {
        string[] parts = value.Split('/');
        if (parts.Length != 2)
            throw new ArgumentException($"Invalid model reference '{value}'. Expected format: pool/model-id.");

        return new() { Pool = parts[0], ModelId = parts[1] };
    }
}
