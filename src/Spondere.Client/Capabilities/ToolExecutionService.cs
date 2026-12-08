using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Capabilities.ToolCalls;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Tools;
using Spondere.Client.Configuration;
using Spondere.Client.Gate;
using Spondere.Client.Gate.Results;
using Spondere.Client.Registries;

namespace Spondere.Client.Capabilities;

internal sealed class ToolExecutionService : IToolExecution
{
    private readonly GateCore _gateCore;
    private readonly ToolRegistry _toolRegistry;
    private readonly string _streamId;
    private readonly string _runId;
    private readonly ClientSettings _settings;
    private readonly IInstanceOrchestrator _orchestrator;

    internal ToolExecutionService(GateCore gateCore, ToolRegistry toolRegistry, string streamId, string runId, ClientSettings settings, IInstanceOrchestrator orchestrator)
    {
        _gateCore = gateCore;
        _toolRegistry = toolRegistry;
        _streamId = streamId;
        _runId = runId;
        _settings = settings;
        _orchestrator = orchestrator;
    }

    public async Task<ToolCallGateResult> RequestToolCallAsync(ToolCallGateRequest request, IEventEmitter eventEmitter, CancellationToken cancellationToken)
    {
        if(!_toolRegistry.TryGetTool(request.ToolName, out ITool? tool) || tool is null)
            return ToolCallGateResult.Failed("No Such Tool");

        ToolDescriptor descriptor = tool.Descriptor;
        IReadOnlyDictionary<string, object?> args = ParseArguments(request);
        if (!TryValidateArguments(args, descriptor, out var validatedArgs, out var toolCallGateResult)) return toolCallGateResult!;

        GateRequest gateRequest = new(request.ToolName, descriptor.DisplayName, validatedArgs, _streamId, _runId, descriptor.Parameters);
        GateResult gateResult = await _gateCore.EvaluateAsync(gateRequest, cancellationToken);

        await EmitGateCompletedEventAsync(eventEmitter, gateResult, cancellationToken);

        if (gateResult.Outcome == GateOutcome.EndRun)
            return ToolCallGateResult.EndRun();
        if (gateResult.Outcome == GateOutcome.Deny)
            return ToolCallGateResult.Denied(WithUserNote([ContentPayload.FromText(gateResult.Reason)], gateResult));

        if (!TryGetToolCapabilities(tool, gateResult, out var failed, out var capabilities))
            return failed! with { ToolCallResult = WithUserNote(failed.ToolCallResult, gateResult) };

        ToolContext toolContext = new ToolContext(validatedArgs, capabilities, _streamId);
        ToolResult toolResult = await tool.ExecuteAsync(toolContext, cancellationToken);

        if (cancellationToken.IsCancellationRequested)
            throw new OperationCanceledException(cancellationToken);

        IReadOnlyList<ContentPayload> toolOutput = WithUserNote(toolResult.Content, gateResult);

        return toolResult.IsSuccess
            ? ToolCallGateResult.Succeeded(toolOutput)
            : ToolCallGateResult.Failed(toolOutput);
    }

    private bool TryGetToolCapabilities(ITool tool, GateResult gateResult, out ToolCallGateResult? failed, out Dictionary<Type, object> capabilities)
    {
        capabilities = new();
        failed = null;

        if (tool.Descriptor.Capabilities is not null)
        {
            foreach (Type capabilityType in tool.Descriptor.Capabilities)
            {
                if (capabilityType == typeof(IFileSystemAccess))
                {
                    if (gateResult.Envelope is null)
                    {
                        failed = ToolCallGateResult.Failed("The gate permitted the call but produced no path envelope.");
                        return false;
                    }

                    capabilities[capabilityType] = new FileSystemAccess(gateResult.Envelope, _settings.MoveToTrash, _settings.TrashDir);
                }
                else if (capabilityType == typeof(IImageOptimizer))
                {
                    capabilities[capabilityType] = new ImageOptimizer(_settings);
                }
                else if (capabilityType == typeof(IInstanceOrchestrator))
                {
                    capabilities[capabilityType] = _orchestrator;
                }
            }
        }

        return true;
    }

    /// <summary>Prepends the user's note to the content the model will read as the tool result.</summary>
    /// <remarks>
    /// A note is only present when the gate held the call and the user typed one. It is prefixed with a marker the
    /// model can read and a closing marker so the note's extent is unambiguous. The note rides a leading text part:
    /// prepended to the first text part when there is one, otherwise inserted as its own leading part. Paths where
    /// the gate never held the call pass the content through unchanged.
    /// </remarks>
    private static IReadOnlyList<ContentPayload> WithUserNote(IReadOnlyList<ContentPayload> content, GateResult gateResult)
    {
        string? note = gateResult.HoldResolution?.Message;
        if (string.IsNullOrWhiteSpace(note))
            return content;

        string prefix = $"[User Note] {note.Trim()} [End User Note]\n";
        if (content.Count > 0 && content[0].Text is { } firstText)
            return [ContentPayload.FromText(prefix + firstText), .. content.Skip(1)];

        return [ContentPayload.FromText(prefix.TrimEnd('\n')), .. content];
    }

    private ValueTask EmitGateCompletedEventAsync(IEventEmitter eventEmitter, GateResult gateResult, CancellationToken cancellationToken)
    {
        return eventEmitter.EmitAsync(
            SemanticEventTypes.GateCompleted,
            new Dictionary<string, object>()
            {
                [EventDataFields.Status] = gateResult.Outcome.ToString(),
                [EventDataFields.Reason] = gateResult.Reason
            },
            null,
            cancellationToken
        );
    }

    private IReadOnlyDictionary<string, object?> ParseArguments(ToolCallGateRequest request)
    {
        string json = request.Arguments ?? "{}";
        IReadOnlyDictionary<string, object?> args = JsonSerializer.Deserialize<IReadOnlyDictionary<string, object?>>(json) ?? new Dictionary<string, object?>();
        return args;
    }

    private bool TryValidateArguments(IReadOnlyDictionary<string, object?> arguments, ToolDescriptor descriptor,
        out Dictionary<string, object> validatedArgs, out ToolCallGateResult? toolCallGateResult)
    {
        validatedArgs = new Dictionary<string, object>();

        toolCallGateResult = null;

        if (descriptor.Parameters is null || descriptor.Parameters.Count == 0 )
            return true;

        var checkRequired = new HashSet<string>(descriptor.Parameters
            .Where(p => p.Required)
            .Select(p =>p.ParameterName));

        foreach (var arg in arguments)
        {
            string paramName = arg.Key;
            ToolParameterDeclaration? param = descriptor.Parameters.FirstOrDefault(p => p.ParameterName == paramName);
            if(param is null)
            {
                toolCallGateResult = ToolCallGateResult.Failed($"Unknown parameter '{paramName}' was passed in the tool call.");
                return false;
            }

            if(checkRequired.Contains(paramName))
                checkRequired.Remove(paramName);

            if(arg.Value is null)
            {
                string valueMissing = param.Required ?
                    $"Parameter '{paramName}' is required and must have a value." :
                    $"Parameter '{paramName}' was provided with no value, please provide a value or omit the parameter from the call.";

                toolCallGateResult = ToolCallGateResult.Failed(valueMissing);
                return false;
            }

            if (!TryDeserializeValue(arg.Value, param.ValueType, arg.Key, out object? deserialized, out var result))
            {
                toolCallGateResult = result!;
                return false;
            }

            validatedArgs[paramName] = deserialized!;
        }

        if(checkRequired.Count > 0)
        {
            toolCallGateResult = ToolCallGateResult.Failed($"Missing Required Parameters: {string.Join(",", checkRequired)}");
            return false;
        }

        return true;
    }

    private static bool TryDeserializeValue(object value, string valueType, string argName, out object? deserialized, out ToolCallGateResult? result)
    {
        Type? expectedType = Type.GetType(valueType);
        if (expectedType is null)
        {
            deserialized = null;
            result = ToolCallGateResult.Failed($"'{argName}' has an unknown parameter type '{valueType}'");
            return false;
        }

        if (value is JsonElement element)
        {
            try
            {
                deserialized = element.Deserialize(expectedType);
                result = null;
                return true;
            }
            catch (JsonException)
            {
                deserialized = null;
                result = ToolCallGateResult.Failed($"'{argName}' value did not match the declared parameter type '{expectedType.Name}'");
                return false;
            }
        }

        deserialized = value;
        result = null;
        return true;
    }

}
