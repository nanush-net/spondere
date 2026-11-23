using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Capabilities.ToolCalls;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Tools;
using Spondere.Client.Gate;
using Spondere.Client.Gate.Results;
using Spondere.Client.Registries;

namespace Spondere.Client.Capabilities;

internal sealed class ToolExecutionService : IToolExecution
{
    private readonly GateCore _gateCore;
    private readonly ToolRegistry _toolRegistry;
    private readonly string _streamId;

    internal ToolExecutionService(GateCore gateCore, ToolRegistry toolRegistry, string streamId)
    {
        _gateCore = gateCore;
        _toolRegistry = toolRegistry;
        _streamId = streamId;
    }

    public async Task<ToolCallGateResult> RequestToolCallAsync(ToolCallGateRequest request, IEventEmitter eventEmitter, CancellationToken cancellationToken)
    {
        if(!_toolRegistry.TryGetTool(request.ToolName, out ITool? tool) || tool is null)
            return ToolCallGateResult.Failed("No Such Tool");

        ToolDescriptor descriptor = tool.Descriptor;
        IReadOnlyDictionary<string, object?> args = ParseArguments(request);
        if (!TryValidateArguments(args, descriptor, out var validatedArgs, out var toolCallGateResult)) return toolCallGateResult!;

        GateRequest gateRequest = new(request.ToolName, validatedArgs, _streamId, descriptor.Parameters);
        GateResult gateResult = await _gateCore.EvaluateAsync(gateRequest, cancellationToken);

        if (gateResult.Outcome == GateOutcome.EndRun)
            return ToolCallGateResult.EndRun(gateResult.Reason);
        if (gateResult.Outcome == GateOutcome.Deny)
            return ToolCallGateResult.Denied(gateResult.Reason);


        await EmitGateCompletedEventAsync(eventEmitter, gateResult, cancellationToken);

        if (!TryGetToolCapabilities(tool, gateResult, out var failed, out var capabilities))
            return failed!;

        ToolContext toolContext = new ToolContext(validatedArgs, capabilities);
        ToolResult toolResult = await tool.ExecuteAsync(toolContext, cancellationToken);

        if (!toolResult.IsSuccess)
            return ToolCallGateResult.Failed(toolResult.Content);

        return ToolCallGateResult.Succeeded(toolResult.Content);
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

                    capabilities[capabilityType] = new FileSystemAccess(gateResult.Envelope);
                }
            }
        }

        return true;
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
