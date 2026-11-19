using System.IO;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Abstractions.Inference;

/// <summary>Translates between the canonical request and result shapes and one provider's wire format.</summary>
/// <remarks>
/// The provider adapter seam. A dispatcher owns HTTP transport; an adapter owns serialization, the request
/// path, and response parsing. A new provider implements this interface and registers with the dispatcher.
/// An adapter is pure serialization: the content arrives resolved, so an adapter fetches nothing.
/// </remarks>
public interface IInferenceAdapter
{
    /// <summary>The provider's API path, appended to the endpoint URL.</summary>
    /// <value>A path starting with a slash, for example "/v1/chat/completions".</value>
    string RequestPath { get; }

    /// <summary>Serializes a request into the provider's wire format.</summary>
    /// <param name="request">The composed inference request.</param>
    /// <returns>The serialized request body. Never null.</returns>
    string SerializeRequest(LlmInferenceRequest request);

    /// <summary>Builds the provider's authentication headers.</summary>
    /// <remarks>
    /// Wiring for authentication is provider-specific - one provider wants a bearer token, another a key
    /// header - so it belongs to the adapter rather than to the transport. The dispatcher applies whatever
    /// comes back and knows nothing about the scheme.
    /// </remarks>
    /// <param name="apiKey">The endpoint's credential, or null when the endpoint has none.</param>
    /// <returns>The headers to send. Never null; empty when the provider needs none or no credential was supplied.</returns>
    IReadOnlyList<KeyValuePair<string, string>> RequestHeaders(string? apiKey);

    /// <summary>Reads a provider's streaming response into the canonical result.</summary>
    /// <param name="reader">Reader over the provider's response stream.</param>
    /// <param name="contentStream">Stream to receive live tokens, or null when the caller wants no live content.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The parsed result. The result carries the response content and, when the provider supplies it, reasoning content and a finish reason.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<InferenceResult> ParseStreamingResponseAsync(
        StreamReader reader,
        IContentStream? contentStream,
        CancellationToken cancellationToken);
}
