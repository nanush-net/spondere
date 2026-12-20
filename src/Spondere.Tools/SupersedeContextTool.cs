using System.Text.Json;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

/// <summary>Removes or replaces context items by their seq number, as a batch of edits.</summary>
/// <remarks>
/// The tool is the content authority: it decides which payloads to return. Each valid replace edit contributes
/// one text payload with the edit's summary; remove edits and invalid edits contribute none. The calling node
/// is the directive authority: it validates the edits independently, builds the content entries, and emits the
/// tool-call event. The tool never touches the tape and never handles content references.
/// </remarks>
public sealed class SupersedeContextTool : ITool
{
    /// <summary>The tool's declaration: identity, parameters, and gate declarations.</summary>
    public ToolDescriptor Descriptor { get; } = new(
        ToolName: ToolNames.SupersedeContext,
        DisplayName: "Supersede Context",
        Description: "Remove or replace context items by their seq number. Each [seq: N] marker identifies one item's immutable, stable seq - it is an id assigned when the item was created, not a position in the visible window. The window may omit items (operational events do not appear), so seqs are not contiguous and gaps are normal. You may target a whole range, including seqs you have not seen - e.g. \"510-590\" is valid even if some seqs in it are not shown to you. Never invent a seq number: use only seqs shown in markers, or ranges anchored to seqs shown. Replacements substitute the targeted items with a summary. Removals drop items entirely. All edits in one call apply as a batch.",
        Parameters:
        [
            new ToolParameterDeclaration(
                ParameterName: "edits",
                Description: "The edits to apply. Each edit targets seqs and either removes or replaces them.",
                ValueType: "array",
                Required: true,
                Children:
                [
                    new ToolParameterDeclaration("targets", "Comma-separated seqs, dash for ranges. Example: \"12-45,78,100-110\". Seqs are stable ids, not positions - ranges may span unseen seqs; never invent one.", typeof(string).FullName!, true),
                    new ToolParameterDeclaration("mode", "remove or replace", typeof(string).FullName!, true),
                    new ToolParameterDeclaration("summary", "Replacement text. Required when mode is replace. Omit when mode is remove.", typeof(string).FullName!, false)
                ])
        ],
        Category: "Graph");

    /// <summary>Returns one text payload per valid replace edit, in edit order.</summary>
    /// <remarks>
    /// Reads the <c>edits</c> array from the parameter values as a raw <see cref="JsonElement"/>.
    /// For each valid replace edit (mode "replace" with a non-blank summary), collects the summary text as one
    /// <see cref="ContentPayload.FromText(string)"/>. Remove edits and invalid edits produce no payload;
    /// the calling node detects those independently and reports them on the directive. A remove-only call
    /// succeeds with an empty content list.
    /// </remarks>
    /// <param name="toolContext">The calling tool's context: parameters, capabilities, and the calling stream.</param>
    /// <param name="cancellationToken">Cancels the execution.</param>
    /// <returns>A successful result carrying one text payload per valid replace edit, in edit order, or a failed result when the edits parameter is missing or not a JSON array.</returns>
    public Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!toolContext.ParameterValues.TryGetValue("edits", out object? editsValue) || editsValue is null)
            return Task.FromResult(ToolResult.Fail("The edits parameter is missing."));

        if (editsValue is not JsonElement editsElement || editsElement.ValueKind != JsonValueKind.Array)
            return Task.FromResult(ToolResult.Fail("The edits parameter is not a JSON array."));

        List<ContentPayload> payloads = [];
        foreach (JsonElement element in editsElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
                continue;

            string? mode = ReadString(element, "mode");
            string? summary = ReadString(element, "summary");

            if (!string.Equals(mode, "replace", StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.IsNullOrWhiteSpace(summary))
                continue;

            payloads.Add(ContentPayload.FromText(summary));
        }

        return Task.FromResult(ToolResult.Success(payloads));
    }

    /// <summary>Reads a string property from a JSON object, or null when it is absent or not a string.</summary>
    private static string? ReadString(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
