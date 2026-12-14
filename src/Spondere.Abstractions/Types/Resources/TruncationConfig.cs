namespace Spondere.Abstractions.Types.Resources;

/// <summary>The truncation settings for a context window.</summary>
/// <remarks>
/// A view-time filter, not a tape event: the extractor applies these settings after the forward walk and
/// drops content from the context window without writing anything to the stream. Token truncation drops
/// items from the front once the estimated token total exceeds <see cref="TokenThreshold"/>, down to
/// <see cref="TokenTarget"/>, stopping at the newest user message and never splitting a tool call pair.
/// Image truncation drops the oldest images (message image parts and tool-call
/// pairs with image results) until the image count is at <see cref="ImageCountTarget"/>. Two image triggers
/// exist — <see cref="ImageCountThreshold"/> and <see cref="ImageMbThreshold"/> — and either one fires image
/// truncation. Each mechanism has its own toggle; <see cref="TruncateTogether"/> couples them so any single
/// trigger fires both truncations in the same pass. Both toggles off leaves the context window untouched.
/// Both thresholds are hysteresis pairs: the threshold triggers, the target is the reduction level.
/// </remarks>
public sealed record TruncationConfig : IGraphType
{
    /// <summary>Whether token truncation is enabled.</summary>
    public bool EnableTokenTruncation { get; init; }

    /// <summary>The estimated token total above which token truncation triggers.</summary>
    public int TokenThreshold { get; init; }

    /// <summary>The estimated token total token truncation reduces the context window to.</summary>
    public int TokenTarget { get; init; }

    /// <summary>Whether image truncation is enabled.</summary>
    public bool EnableImageTruncation { get; init; }

    /// <summary>The image count above which image truncation triggers.</summary>
    public int ImageCountThreshold { get; init; }

    /// <summary>The estimated total image payload, in megabytes (1 MB = 1,048,576 bytes), above which image truncation triggers.</summary>
    public decimal ImageMbThreshold { get; init; }

    /// <summary>The image count either image trigger reduces the context window to.</summary>
    public int ImageCountTarget { get; init; }

    /// <summary>Whether any single trigger fires both truncations in the same pass.</summary>
    /// <remarks>When false, token and image truncation trigger and execute independently.</remarks>
    public bool TruncateTogether { get; init; }

    /// <summary>The type metadata for the truncation settings.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(TruncationConfig),
            DisplayName = "Truncation Config",
            SupportsPool = false,
            SupportsEmbedded = true,
            Fields =
            [
                new() { Name = nameof(EnableTokenTruncation), Widget = Widget.CheckBox },
                new() { Name = nameof(TokenThreshold), Widget = Widget.IntField },
                new() { Name = nameof(TokenTarget), Widget = Widget.IntField },
                new() { Name = nameof(EnableImageTruncation), Widget = Widget.CheckBox },
                new() { Name = nameof(ImageCountThreshold), Widget = Widget.IntField },
                new() { Name = nameof(ImageMbThreshold), Widget = Widget.FloatField },
                new() { Name = nameof(ImageCountTarget), Widget = Widget.IntField },
                new() { Name = nameof(TruncateTogether), Widget = Widget.CheckBox },
            ]
        };
}
