using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;
using Microsoft.Extensions.Logging;

namespace Spondere.Inference;

// OpenAI-compatible provider adapter. Translates canonical InferenceRequest
// to /v1/chat/completions JSON and parses SSE streaming responses back to
// canonical InferenceResult. One adapter, shared by both local pool (client
// direct) and server pool (server dispatches to provider).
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
    // not provider concern). Content is always an array of typed parts.
    // stream: true always. Tools + tool_choice sent only when Tools is non-null.
    public string SerializeRequest(InferenceRequest request)
    {
        JsonObject root = new()
        {
            ["model"] = request.Model.ModelId,
            ["stream"] = true
        };

        JsonArray messages = new();
        foreach (InferenceMessage message in request.Messages)
            messages.Add(SerializeMessage(message));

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
            root["tool_choice"] = request.ToolChoice ?? "auto";
        }

        return root.ToJsonString(JsonOptions);
    }

    private static JsonNode SerializeMessage(InferenceMessage message)
    {
        JsonObject msg = new() { ["role"] = message.Role };

        JsonArray parts = new();
        foreach (ContentPart part in message.Content)
            parts.Add(SerializeContentPart(part));

        msg["content"] = parts;

        return msg;
    }

    private static JsonNode SerializeContentPart(ContentPart part)
    {
        JsonObject obj = new() { ["type"] = part.Type };

        if (part.Type == "text")
            obj["text"] = part.Text;
        else if (part.Type == "image_url")
            obj["image_url"] = new JsonObject { ["url"] = part.Url };
        else if (part.Type == "audio")
            obj["input_audio"] = new JsonObject { ["url"] = part.Url };

        return obj;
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
    // channel, accumulates full text. Returns InferenceResult on [DONE].
    public async Task<InferenceResult> ParseStreamingResponseAsync(
        StreamReader reader,
        IContentStream? contentStream,
        CancellationToken cancellationToken)
    {
        StringBuilder content = new();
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

            if (choice.TryGetProperty("delta", out JsonElement delta) &&
                delta.TryGetProperty("content", out JsonElement contentElement) &&
                contentElement.ValueKind == JsonValueKind.String)
            {
                string token = contentElement.GetString()!;
                content.Append(token);
                contentStream?.GetChannel("response").WriteToken(token);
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
            FinishReason = finishReason
        };
    }
}