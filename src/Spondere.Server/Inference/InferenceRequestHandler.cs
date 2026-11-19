using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types.Resources;
using Spondere.Inference;

namespace Spondere.Server.Inference;

/// <summary>Orchestrates one inference request: starts the work, manages its session, and streams its output.</summary>
/// <remarks>
/// The handler owns orchestration; the endpoints are thin delegates.
/// </remarks>
internal sealed class InferenceRequestHandler
{
    private static readonly JsonSerializerOptions WireJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly InferenceDispatcher _dispatcher;
    private readonly InferenceSessionManager _sessionManager;
    private readonly ILogger<InferenceRequestHandler> _logger;

    public InferenceRequestHandler(
        InferenceDispatcher dispatcher,
        InferenceSessionManager sessionManager,
        ILogger<InferenceRequestHandler> logger)
    {
        _dispatcher = dispatcher;
        _sessionManager = sessionManager;
        _logger = logger;
    }

    /// <summary>Starts an inference request and streams its output.</summary>
    /// <remarks>
    /// Inference runs as a background task, so it continues even when the requesting client disconnects. The
    /// buffer is the source of truth, and a later reconnect reads from it.
    /// The method returns once the subscriber has drained everything, including the result line, or the client
    /// disconnects.
    /// </remarks>
    /// <param name="request">The inference request to dispatch.</param>
    /// <param name="userId">Id of the user the request is scoped to.</param>
    /// <param name="requestId">Id minted for the request.</param>
    /// <param name="output">Stream to write the response lines to.</param>
    /// <param name="cancellationToken">Cancels the drain. Does not cancel the inference itself.</param>
    internal async Task StartAsync(
        LlmInferenceRequest request,
        string userId,
        string requestId,
        Stream output,
        CancellationToken cancellationToken)
    {
        string sessionKey = $"{userId}/{requestId}";

        ServerContentStream stream = new(requestId);
        _sessionManager.GetOrAdd(sessionKey, stream);

        _ = RunInferenceAsync(request, stream, sessionKey, CancellationToken.None);

        BufferSubscriber subscriber = new(stream, output, 0);
        await subscriber.DrainAsync(cancellationToken);
    }

    /// <summary>Reconnects to an existing inference request and streams from a cursor.</summary>
    /// <param name="requestId">Id of the request to reconnect to.</param>
    /// <param name="userId">Id of the user the request is scoped to.</param>
    /// <param name="from">Cursor position to resume from.</param>
    /// <param name="output">Stream to write the response lines to.</param>
    /// <param name="cancellationToken">Cancels the drain.</param>
    /// <returns>False when the session is unknown or has expired; true when it was drained.</returns>
    internal async Task<bool> TryReconnectAsync(
        string requestId,
        string userId,
        int from,
        Stream output,
        CancellationToken cancellationToken)
    {
        string sessionKey = $"{userId}/{requestId}";

        ServerContentStream? stream = _sessionManager.Get(sessionKey);
        if (stream is null)
            return false;

        BufferSubscriber subscriber = new(stream, output, from);
        await subscriber.DrainAsync(cancellationToken);
        return true;
    }

    /// <summary>Runs inference and writes its outcome to the buffer.</summary>
    /// <remarks>
    /// The result, or the failure message, is appended as a line. The stream is marked complete and session
    /// cleanup is scheduled whether inference succeeded, failed, or was cancelled.
    /// </remarks>
    /// <param name="request">The inference request to dispatch.</param>
    /// <param name="stream">The buffer the output is written to.</param>
    /// <param name="sessionKey">Key of the session the request belongs to.</param>
    /// <param name="cancellationToken">Cancels the inference.</param>
    private async Task RunInferenceAsync(
        LlmInferenceRequest request,
        ServerContentStream stream,
        string sessionKey,
        CancellationToken cancellationToken)
    {
        try
        {
            InferenceResult result = await _dispatcher.InvokeAsync(request, stream, cancellationToken);
            string resultLine = JsonSerializer.Serialize(new { result }, WireJsonOptions);
            stream.AppendLine(resultLine);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Inference cancelled for session {SessionKey}", sessionKey);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Inference failed for session {SessionKey}", sessionKey);
            string errorLine = JsonSerializer.Serialize(new { error = ex.Message }, WireJsonOptions);
            stream.AppendLine(errorLine);
        }
        finally
        {
            stream.MarkCompleted();
            _sessionManager.ScheduleCleanup(sessionKey);
        }
    }
}
