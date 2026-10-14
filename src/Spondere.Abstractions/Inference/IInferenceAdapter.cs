using System.IO;
using Spondere.Abstractions.Capabilities.Interfaces;

namespace Spondere.Abstractions.Inference;

// Provider adapter seam. Translates between canonical LlmInferenceRequest/
// InferenceResult and a specific provider's wire format. The dispatcher owns
// HTTP transport; the adapter owns serialization, request path, and response
// parsing. Pure serialization - the extractor resolved the content, so the
// adapter fetches nothing (D-GE-062). New providers implement this interface and
// register with the dispatcher.
public interface IInferenceAdapter
{
    // Provider-specific API path appended to the endpoint URL
    // (e.g. "/v1/chat/completions" for OpenAI-compatible, "/v1/messages" for Anthropic).
    string RequestPath { get; }

    string SerializeRequest(LlmInferenceRequest request);

    Task<InferenceResult> ParseStreamingResponseAsync(
        StreamReader reader,
        IContentStream? contentStream,
        CancellationToken cancellationToken);
}
