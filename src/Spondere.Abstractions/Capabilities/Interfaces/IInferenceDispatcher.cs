using Spondere.Abstractions.Inference;

namespace Spondere.Abstractions.Capabilities.Interfaces;

// Dispatches inference requests to a provider endpoint. The composition root
// wires the implementation: local pool -> InferenceDispatcher direct to endpoint,
// server pool -> RemoteInferenceDispatcher through Spondere server.
// The node requests inference; the app resolves who dispatches.
public interface IInferenceDispatcher : ICapability
{
    Task<InferenceResult> InvokeAsync(LlmInferenceRequest request, IContentStream? contentStream, CancellationToken cancellationToken);
}