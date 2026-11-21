using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Abstractions.Capabilities.Interfaces;

/// <summary>Dispatches an inference request to a provider endpoint.</summary>
/// <remarks>
/// Declared as a capability on a node's descriptor. The composition root wires the implementation, so a
/// node requests inference and the application decides who dispatches it.
/// A provider or transport failure surfaces to the caller as the implementation's own exception.
/// </remarks>
public interface IInferenceDispatcher : INodeCapability
{
    /// <summary>Invokes inference and returns the structured result.</summary>
    /// <param name="request">The composed inference request.</param>
    /// <param name="contentStream">Stream to receive live response and thinking tokens, or null when the caller wants no live content.</param>
    /// <param name="cancellationToken">Cancels the dispatch. Signalled while inference is in flight.</param>
    /// <returns>The provider's result. The result carries the response content and, when the provider supplies it, reasoning content and a finish reason.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<InferenceResult> InvokeAsync(LlmInferenceRequest request, IContentStream? contentStream, CancellationToken cancellationToken);
}
