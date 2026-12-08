import { useEditorStore, type EditorDocument } from "../../store/editorStore";
import type { NodeDescriptorDto } from "../../types/editor";
import { CollapsibleSection } from "../ui/CollapsibleSection";

// The archetype's entry point: the trigger node the dispatcher invokes to hand
// the graph its entry payload. One node serves both directions - a dispatch from
// a manager and a reply from a worker - told apart by the payload, not by
// declaration. Shown when no node is selected, next to the variable and
// projection sections, because the entry point belongs to the archetype rather
// than to any one node.
//
// The candidates are the graph's trigger nodes whose outputs carry a string
// payload: a trigger with no string output cannot take the dispatch payload, so
// it is not offered. The graph hash binds the selection, so changing it drops
// the validated badge like any structural edit.
const PAYLOAD_TYPE = "StringValue";

export function EntryPointPanel({
  editorKey,
  doc,
  descriptors,
}: {
  editorKey: string;
  doc: EditorDocument;
  descriptors: NodeDescriptorDto[];
}) {
  const candidates = doc.nodes.filter((node) => {
    const descriptor = descriptors.find((d) => d.nodeType === node.nodeType);
    return (
      descriptor?.isTrigger === true &&
      descriptor.outputPorts.some((port) => port.typeName === PAYLOAD_TYPE)
    );
  });

  const bound = doc.entryNodeId;
  const boundIsCandidate = bound !== null && candidates.some((node) => node.nodeId === bound);

  const select = (nodeId: string) => {
    useEditorStore.getState().setEntryNodeId(editorKey, nodeId === "" ? null : nodeId);
  };

  return (
    <CollapsibleSection title="Entry Point">
      <div className="node-inspector__association">
        <select
          className="node-inspector__select node-inspector__select--compact"
          value={boundIsCandidate ? bound : ""}
          onChange={(event) => select(event.target.value)}
          aria-label="Entry point"
        >
          <option value="">No entry point</option>
          {candidates.map((node) => (
            <option key={node.nodeId} value={node.nodeId}>
              {node.displayName ?? node.nodeType} - {node.nodeId.slice(-4)}
            </option>
          ))}
        </select>

        {bound !== null && !boundIsCandidate && (
          <div className="node-inspector__note">
            The bound node is not a trigger with a string payload output. Pick a
            node above or clear the binding.
          </div>
        )}
        {candidates.length === 0 && (
          <div className="node-inspector__note">
            The graph has no trigger node with a string output to bind.
          </div>
        )}
        {candidates.length > 0 && bound === null && (
          <div className="node-inspector__note">
            Not set. Another agent cannot dispatch work to this archetype until
            one is bound.
          </div>
        )}
      </div>
    </CollapsibleSection>
  );
}
