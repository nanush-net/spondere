using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Engine.Validation;
using Spondere.Core.Events;
using Spondere.Core.Graphs;

namespace Spondere.Client.Services.Runs;

public sealed partial class RunService // Variables
{
    /// <summary>Seeds each variable's default onto the tape when no prior write exists.</summary>
    /// <remarks>
    /// Called from BuildRuntimeAsync after the runtime is created and before the method returns, so the seed is on
    /// the tape before the first run can start. The seed is a stream-level <see cref="SemanticEventTypes.VariableWritten"/>
    /// event (run id, node id, and node type null) whose content is the default value as text.
    /// A variable that already has a write on the tape, seed or real, is skipped, so repeated builds do not
    /// re-seed. A default edited after the first seed does not reach the tape; the stale seed stands until the
    /// graph is migrated.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream whose tape is seeded.</param>
    /// <param name="validatedGraph">The validated graph whose declared variables to seed.</param>
    /// <param name="bus">The stream's event bus. The seed is appended through it.</param>
    /// <param name="cancellationToken">Cancels the tape read and the seed writes.</param>
    private async Task SeedVariableDefaultsAsync(
        string eventStreamId,
        IValidatedGraph validatedGraph,
        IEventBus bus,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<VariableDeclaration> variables = validatedGraph.ArchetypeGraph.Variables;
        if (variables.Count == 0)
            return;

        IReadOnlyList<string> lines = await _eventStreamStore.ReadAllAsync(eventStreamId, cancellationToken);

        HashSet<string> writtenIds = [];

        foreach (string line in lines)
        {
            EventEnvelope? envelope = JsonSerializer.Deserialize<EventEnvelope>(line, SpondereJson.Options);
            if (envelope is null || envelope.Type != SemanticEventTypes.VariableWritten)
                continue;

            string? id = ReadVariableId(envelope);
            if (id is { Length: > 0 })
                writtenIds.Add(id);
        }

        foreach (VariableDeclaration variable in variables)
        {
            if (writtenIds.Contains(variable.VariableId))
                continue;

            await SeedOneVariableAsync(bus, variable, cancellationToken);
        }
    }

    /// <summary>Stores the default value as content and appends the seed event for one variable.</summary>
    /// <remarks>The seed's content is the default value as UTF-8 text; readers decode it with their own type.</remarks>
    /// <param name="bus">The stream's event bus. The seed is appended through it.</param>
    /// <param name="variable">The variable to seed.</param>
    /// <param name="cancellationToken">Cancels the content store and the append.</param>
    private async Task SeedOneVariableAsync(
        IEventBus bus,
        VariableDeclaration variable,
        CancellationToken cancellationToken)
    {
        ContentEntry entry = ContentEntry.FromText(variable.DefaultValue);

        byte[] bytes = Encoding.UTF8.GetBytes(variable.DefaultValue);
        await _contentStore.StoreAsync(entry.ContentInfo.ContentRef, bytes, cancellationToken);

        EventEnvelope envelope = new(
            type: SemanticEventTypes.VariableWritten,
            schemaVersion: EventEnvelope.CurrentSchemaVersion,
            timestamp: DateTimeOffset.UtcNow,
            runId: null,
            parentRunId: null,
            nodeId: null,
            nodeType: null,
            loopContext: null,
            seq: null,
            data: new Dictionary<string, object?>
            {
                [EventDataFields.VariableId] = variable.VariableId,
                [EventDataFields.VariableName] = variable.Name,
            },
            contentInfos: [entry.ContentInfo]);

        await bus.AppendAsync(envelope, cancellationToken);
    }

    /// <summary>Reads the variable id field off a variable-written event's payload.</summary>
    /// <remarks>The payload round-trips through JSON, so the value arrives as a <see cref="System.Text.Json.JsonElement"/>.</remarks>
    /// <param name="envelope">The event to read.</param>
    /// <returns>The variable id, or null when the payload carries none.</returns>
    private static string? ReadVariableId(EventEnvelope envelope)
    {
        if (envelope.Data is not JsonElement { ValueKind: JsonValueKind.Object } data)
            return null;
        if (!data.TryGetProperty(EventDataFields.VariableId, out JsonElement element))
            return null;
        return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
    }
}
