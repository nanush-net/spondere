using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client.Services.Inference;

/// <summary>Routes a dispatch to the dispatcher that owns the endpoint's scope.</summary>
/// <remarks>
/// One routing mechanism, one discriminator: the scope the resolved endpoint reference on the request carries.
/// A client-scope endpoint dispatches in this process; a server-scope endpoint dispatches through the server,
/// which resolves the same reference against its own pool and credential store.
/// The scope is per-request data, so the composition root registers this router rather than choosing a
/// dispatcher up front.
/// </remarks>
internal sealed class RoutingDispatcher : IInferenceDispatcher
{
    private readonly IInferenceDispatcher _client;
    private readonly IInferenceDispatcher _server;

    /// <summary>Creates a router over the two dispatchers.</summary>
    /// <param name="client">Dispatcher for a client-scope endpoint.</param>
    /// <param name="server">Dispatcher for a server-scope endpoint.</param>
    internal RoutingDispatcher(IInferenceDispatcher client, IInferenceDispatcher server)
    {
        _client = client;
        _server = server;
    }

    /// <summary>Invokes inference through the dispatcher that owns the endpoint's scope.</summary>
    /// <param name="request">The composed inference request. Its model reference must be resolved.</param>
    /// <param name="contentStream">Stream to receive live tokens, or null when the caller wants no live content.</param>
    /// <param name="cancellationToken">Cancels the dispatch.</param>
    /// <returns>The provider's result. Never null.</returns>
    /// <exception cref="InvalidOperationException">The request carries an unresolved endpoint, or one whose scope is unknown.</exception>
    public Task<InferenceResult> InvokeAsync(LlmInferenceRequest request, IContentStream? contentStream, CancellationToken cancellationToken)
    {
        EndpointRef endpoint = request.Endpoint;

        IInferenceDispatcher dispatcher = endpoint.Scope switch
        {
            ComponentScope.Client => _client,
            ComponentScope.Server => _server,
            _ => throw new InvalidOperationException(
                $"Endpoint reference '{endpoint.PoolEntryId}' carries an unknown scope '{endpoint.Scope}'.")
        };

        return dispatcher.InvokeAsync(request, contentStream, cancellationToken);
    }
}
