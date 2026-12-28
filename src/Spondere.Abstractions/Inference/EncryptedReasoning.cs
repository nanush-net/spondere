namespace Spondere.Abstractions.Inference;

/// <summary>The marker that identifies an encrypted-reasoning payload in the content path.</summary>
/// <remarks>
/// An encrypted reasoning blob rides as a text entry whose <see cref="Content.ContentInfo.FileFormat"/> is set
/// to <see cref="FileFormat"/>. The marker is what lets the emitting node route the part to the encrypted
/// reasoning event instead of the visible thinking channel, and what lets an adapter re-identify the part on
/// replay. Marked parts are never shown to the user.
/// </remarks>
public static class EncryptedReasoning
{
    /// <summary>The <see cref="Content.ContentInfo.FileFormat"/> value marking an encrypted reasoning payload.</summary>
    public const string FileFormat = "encrypted-reasoning";
}
