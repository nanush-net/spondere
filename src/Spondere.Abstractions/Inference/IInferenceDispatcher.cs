using Spondere.Abstractions.Content;

namespace Spondere.Abstractions.Inference;

// Dispatches inference requests to a provider endpoint. The composition root
// wires the implementation: local pool -> InferenceDispatcher direct to endpoint,
// server pool -> RemoteInferenceDispatcher through Spondere server.
// The node requests inference; the app resolves who dispatches.
public interface IInferenceDispatcher
{
    Task<InferenceResult> InvokeAsync(InferenceRequest request, IContentStream? contentStream, CancellationToken cancellationToken);
}
