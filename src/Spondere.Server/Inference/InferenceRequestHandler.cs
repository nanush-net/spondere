using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Inference;
using Spondere.Inference;

namespace Spondere.Server.Inference;

// Orchestrates inference request lifecycle: starts the inference background
// task, manages the session, and creates subscribers that drain the shared
// buffer to an output stream. The handler owns the orchestration;
// the endpoints are thin delegates.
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

    // Start a new inference request. Creates the session, fires the inference
    // background task, then runs a subscriber to drain tokens to the output
    // stream. Returns when the subscriber has drained all data
    // (including the result line) or the client disconnects.
    internal async Task StartAsync(
        InferenceRequest request,
        string tenantId,
        string requestId,
        Stream output,
        CancellationToken cancellationToken)
    {
        string sessionKey = $"{tenantId}/{requestId}";

        ServerContentStream stream = new(requestId);
        _sessionManager.GetOrAdd(sessionKey, stream);

        // Fire inference as a background task. CancellationToken.None:
        // inference continues even if the POST client disconnects.
        // The buffer is the source of truth; a GET reconnect can pick up.
        _ = RunInferenceAsync(request, stream, sessionKey, CancellationToken.None);

        BufferSubscriber subscriber = new(stream, output, 0);
        await subscriber.DrainAsync(cancellationToken);
    }

    // Reconnect to an existing inference session. Creates a subscriber at
    // the client's cursor position and drains from there. Returns false if
    // the session is not found (expired or unknown).
    internal async Task<bool> TryReconnectAsync(
        string requestId,
        string tenantId,
        int from,
        Stream output,
        CancellationToken cancellationToken)
    {
        string sessionKey = $"{tenantId}/{requestId}";

        ServerContentStream? stream = _sessionManager.Get(sessionKey);
        if (stream is null)
            return false;

        BufferSubscriber subscriber = new(stream, output, from);
        await subscriber.DrainAsync(cancellationToken);
        return true;
    }

    // Background inference task. Dispatches to the provider, writes the
    // result line to the buffer, then marks completion and schedules cleanup.
    private async Task RunInferenceAsync(
        InferenceRequest request,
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