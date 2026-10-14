using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;
using Microsoft.Extensions.Logging;

namespace Spondere.Inference;

// OpenAI-compatible provider adapter. Translates a fully-resolved
// LlmInferenceRequest to /v1/chat/completions JSON and parses SSE streaming
// responses back to canonical InferenceResult. One adapter, shared by both
// local pool (client direct) and server pool (server dispatches to provider).
// Pure serialization: the extractor resolved the content, so the adapter fetches
// nothing and holds no content store (D-GE-062).
public sealed class OpenAIAdapter : IInferenceAdapter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ILogger<OpenAIAdapter> _logger;

    public OpenAIAdapter(ILogger<OpenAIAdapter> logger)
    {
        _logger = logger;
    }

    public string RequestPath => "/v1/chat/completions";

    // Canonical -> OpenAI request JSON. Model is ModelId only (pool is routing,
    // not provider concern). stream: true always. The system prompt is placed as
    // the leading system message (OpenAI convention), inline for alpha. Runs
    // flatten to a message sequence in seq order; roles come from the item type.
    // Tools + tool_choice sent only when Tools is non-null.
    public string SerializeRequest(LlmInferenceRequest request)
    {
        JsonObject root = new()
        {
            ["model"] = request.Model.ProviderModelId,
            ["stream"] = true
        };

        JsonArray messages = new();

        if (!string.IsNullOrEmpty(request.SystemPrompt))
            messages.Add(new JsonObject { ["role"] = "system", ["content"] = request.SystemPrompt });

        foreach (LlmContextRun run in request.LlmContext.Runs)
        {
            foreach (LlmContextItem item in run.Items)
            {
                string? role = RoleFor(item.Type);
                if (role is null)
                {
                    _logger.LogDebug("Dropping LlmContext item of type {ItemType}: no provider role", item.Type);
                    continue;
                }

                messages.Add(SerializeItem(item, role));
            }
        }

        root["messages"] = messages;

        if (request.Parameters is { } parameters)
        {
            if (parameters.Temperature is { } temperature)
                root["temperature"] = temperature;

            if (parameters.MaxTokens is { } maxTokens)
                root["max_tokens"] = maxTokens;
        }

        if (request.Tools is { } tools && tools.Count > 0)
        {
            JsonArray toolsArray = new();
            foreach (ToolDefinition tool in tools)
                toolsArray.Add(SerializeTool(tool));

            root["tools"] = toolsArray;
            root["tool_choice"] = "auto";
        }

        _logger.LogDebug(
            "Serialized request for model {Model} with {MessageCount} messages",
            request.Model.ProviderModelId, messages.Count);

        return root.ToJsonString(JsonOptions);
    }

    // Item type -> provider role. Thinking is dropped - a model is not fed its
    // own prior reasoning. Unknown types are dropped. tool_call / tool_result
    // roles are the intended mapping; the tool message construction (tool_calls
    // array, tool_call_id) is a placeholder - no tool nodes exist yet.
    private static string? RoleFor(string itemType) => itemType switch
    {
        LlmContextItemTypes.UserInput => "user",
        LlmContextItemTypes.AssistantResponse => "assistant",
        LlmContextItemTypes.ToolCall => "assistant",
        LlmContextItemTypes.ToolResult => "tool",
        _ => null
    };

    private JsonNode SerializeItem(LlmContextItem item, string role)
    {
        JsonObject msg = new() { ["role"] = role };

        JsonArray parts = new();
        foreach (ContentPart part in item.Content)
            parts.Add(SerializeContentPart(part));

        msg["content"] = parts;

        return msg;
    }

    // A resolved part serializes directly: text as text, binary as a base64 data
    // URI (D-GE-062 - the extractor resolved the bytes). The audio/video envelopes
    // are placeholders - no binary content producer exists yet.
    private JsonNode SerializeContentPart(ContentPart part) => part.Type switch
    {
        "text" => new JsonObject { ["type"] = "text", ["text"] = part.Text ?? string.Empty },
        "image" => SerializeBinaryPart("image_url", part),
        "audio" => SerializeBinaryPart("input_audio", part),
        "video" => SerializeBinaryPart("video_url", part),
        _ => UnsupportedContentType(part)
    };

    // A resolved binary part -> the provider's envelope with a base64 data URI.
    // The envelope key equals the type ("image_url", "input_audio", "video_url").
    private JsonNode SerializeBinaryPart(string envelopeKey, ContentPart part)
    {
        if (part.Bytes is not { } bytes)
        {
            _logger.LogError("Binary content part {ContentType} carries no resolved bytes", part.Type);
            throw new InvalidOperationException($"Binary content part '{part.Type}' carries no resolved bytes.");
        }

        string mediaType = part.MediaType ?? "application/octet-stream";
        string dataUri = $"data:{mediaType};base64,{Convert.ToBase64String(bytes.Span)}";
        return new JsonObject { ["type"] = envelopeKey, [envelopeKey] = new JsonObject { ["url"] = dataUri } };
    }

    private JsonNode UnsupportedContentType(ContentPart part)
    {
        _logger.LogError("Content type {ContentType} is not supported by the OpenAI adapter", part.Type);
        throw new NotSupportedException($"Content type '{part.Type}' is not supported by the OpenAI adapter.");
    }

    private static JsonNode SerializeTool(ToolDefinition tool)
    {
        JsonObject function = new() { ["name"] = tool.Name };

        if (tool.Description is not null)
            function["description"] = tool.Description;

        if (tool.ParametersSchema is not null)
            function["parameters"] = JsonNode.Parse(tool.ParametersSchema);

        return new JsonObject
        {
            ["type"] = "function",
            ["function"] = function
        };
    }

    // Parses SSE lines from /v1/chat/completions stream. Extracts
    // choices[0].delta.content, writes tokens to contentStream's "response"
    // channel, accumulates full text. Extracts choices[0].delta.reasoning_content
    // (falling back to delta.reasoning), writes tokens to the "thinking" channel.
    // Returns InferenceResult on [DONE].
    public async Task<InferenceResult> ParseStreamingResponseAsync(
        StreamReader reader,
        IContentStream? contentStream,
        CancellationToken cancellationToken)
    {
        StringBuilder content = new();
        StringBuilder reasoning = new();
        string? finishReason = null;

        while (true)
        {
            string? line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
                break;

            if (line.Length == 0 || !line.StartsWith("data: ", StringComparison.Ordinal))
                continue;

            string data = line["data: ".Length..];
            if (data == "[DONE]")
                break;

            using JsonDocument chunk = JsonDocument.Parse(data);

            if (!chunk.RootElement.TryGetProperty("choices", out JsonElement choices) || choices.GetArrayLength() == 0)
                continue;

            JsonElement choice = choices[0];

            if (choice.TryGetProperty("delta", out JsonElement delta))
            {
                if (TryReadDeltaText(delta, "content", out string contentToken))
                {
                    content.Append(contentToken);

                    if (contentStream is not null)
                        await contentStream.GetChannel("response").WriteTokenAsync(contentToken);
                }

                // Reasoning models stream thinking tokens before content:
                // reasoning_content (DeepSeek/Ollama), falling back to reasoning.
                if (TryReadDeltaText(delta, "reasoning_content", out string reasoningToken) ||
                    TryReadDeltaText(delta, "reasoning", out reasoningToken))
                {
                    reasoning.Append(reasoningToken);

                    if (contentStream is not null)
                        await contentStream.GetChannel("thinking").WriteTokenAsync(reasoningToken);
                }
            }

            if (choice.TryGetProperty("finish_reason", out JsonElement finishElement) &&
                finishElement.ValueKind == JsonValueKind.String)
            {
                finishReason = finishElement.GetString();
            }
        }

        return new InferenceResult
        {
            Content = [ContentPart.FromText(content.ToString())],
            Reasoning = reasoning.Length > 0 ? [ContentPart.FromText(reasoning.ToString())] : null,
            FinishReason = finishReason
        };
    }

    // Reads a string-valued property from a delta object. Returns false when the
    // property is absent or not a string.
    private static bool TryReadDeltaText(JsonElement delta, string propertyName, out string value)
    {
        if (delta.TryGetProperty(propertyName, out JsonElement element) &&
            element.ValueKind == JsonValueKind.String)
        {
            value = element.GetString() ?? string.Empty;
            return true;
        }

        value = string.Empty;
        return false;
    }
}
