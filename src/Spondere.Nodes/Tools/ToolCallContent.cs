using Spondere.Abstractions.Content;

namespace Spondere.Nodes.Tools;

/// <summary>Converts tool result content parts into content entries for event emission.</summary>
internal static class ToolCallContent
{
    /// <summary>Converts tool result content parts into content entries.</summary>
    /// <remarks>A binary part without bytes is a defect in the tool and throws.</remarks>
    /// <param name="parts">The content parts the gate returned for the tool call.</param>
    /// <returns>One entry per part, in order.</returns>
    public static List<ContentEntry> ToContentEntries(IReadOnlyList<ContentPayload> parts)
    {
        List<ContentEntry> entries = new(parts.Count);
        foreach (ContentPayload part in parts)
            entries.Add(ContentEntry.FromPayload(part));

        return entries;
    }
}
