import { useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from "react";
import { useEditorStore } from "../../store/editorStore";
import { useValidationStore } from "../../store/validationStore";
import { useNodeDescriptors } from "../../queries/useNodeDescriptors";
import { groupIssuesByNode } from "../../lib/graphTranslate";
import { editorHistory } from "../../lib/editorHistory";
import { EditableName } from "../ui/EditableName";
import { derivePortView, editConfig, PortRow, type ConfigEdit } from "./NodeInspectorPortRow";
import { FieldWidget } from "../config/FieldWidget";
import { humanizeName } from "../config/fieldLabels";
import type {
  NodeConfig,
  NodeDescriptorDto,
  ValidationIssueDto,
  ValueFieldDto,
} from "../../types/wire";

const EMPTY_ISSUES: ValidationIssueDto[] = [];

interface NodeInspectorProps {
  editorKey: string;
  nodeId: string | null; // null -> empty state
  renameFocusToken: number; // increment to enter display-name edit mode
}

// Docked width bounds. The pane drags by its left edge (the resize handle sits
// on the border, so dragging right shrinks and left grows).
//
// The default is sized for the port cards: a header band holds the name, the
// surfacing control, and three badges on one line. At 280px they did not fit and
// the name was the first thing to be squeezed out.
const INSPECTOR_DEFAULT_WIDTH = 380;
const INSPECTOR_MIN_WIDTH = 300;
const INSPECTOR_MAX_WIDTH = 720;

// Node inspector: the archetype authoring surface, docked in the
// editor viewport. Shows the selected node's full input set with its current
// state and lets the author edit display name and surfacing choices. Emits
// intents to the edit store; never mutates the graph directly.
// The per-port row lives in NodeInspectorPortRow.
export function NodeInspector({ editorKey, nodeId, renameFocusToken }: NodeInspectorProps) {
  const editorDoc = useEditorStore((s) => s.editors[editorKey]);
  const { data: descriptors } = useNodeDescriptors();

  const descriptorMap = new Map<string, NodeDescriptorDto>();
  for (const d of descriptors ?? []) descriptorMap.set(d.nodeType, d);

  const node = editorDoc?.nodes.find((n) => n.nodeId === nodeId) ?? null;
  const descriptor = node ? descriptorMap.get(node.nodeType) ?? null : null;
  const edges = editorDoc?.edges ?? [];

  // Validation issues anchored to the selected node (inspector
  // renderer). Derived from the one result set in validationStore.
  const issues = useValidationStore((s) => s.issues[editorKey] ?? EMPTY_ISSUES);
  const nodeIssues = nodeId ? (groupIssuesByNode(issues).get(nodeId) ?? EMPTY_ISSUES) : EMPTY_ISSUES;

  const displayName = node?.displayName ?? null;

  const [editingPort, setEditingPort] = useState<string | null>(null);
  const [width, setWidth] = useState(INSPECTOR_DEFAULT_WIDTH);
  const resizeCleanupRef = useRef<(() => void) | null>(null);

  // Reset transient edit state when the selection changes. The name field owns
  // its own edit state (EditableName); renameFocusToken drives it directly.
  useEffect(() => {
    setEditingPort(null);
  }, [nodeId]);

  // Remove any in-flight resize listeners on unmount (tab switch mid-drag).
  useEffect(() => {
    return () => {
      resizeCleanupRef.current?.();
    };
  }, []);

  // Drag the left edge to resize. Width grows as the pointer moves left, so the
  // delta is the negated horizontal travel; clamped to the pane's bounds.
  const startResize = (event: ReactPointerEvent<HTMLDivElement>) => {
    event.preventDefault();
    const startX = event.clientX;
    const startWidth = width;
    const onMove = (move: PointerEvent) => {
      const next = startWidth - (move.clientX - startX);
      setWidth(Math.min(INSPECTOR_MAX_WIDTH, Math.max(INSPECTOR_MIN_WIDTH, next)));
    };
    const onUp = () => {
      window.removeEventListener("pointermove", onMove);
      window.removeEventListener("pointerup", onUp);
      resizeCleanupRef.current = null;
    };
    window.addEventListener("pointermove", onMove);
    window.addEventListener("pointerup", onUp);
    resizeCleanupRef.current = onUp;
  };

  if (!node) {
    return (
      <div className="node-inspector" style={{ width }}>
        <div
          className="node-inspector__resize"
          onPointerDown={startResize}
          role="separator"
          aria-orientation="vertical"
          aria-label="Resize inspector"
        />
        <div className="node-inspector__body">
          <div className="node-inspector__empty">Select a node to inspect.</div>
        </div>
      </div>
    );
  }

  // One undo unit per rename gesture. Empty reverts to the type name (null).
  const commitName = (next: string) => {
    editorHistory.beginTransaction(editorKey);
    editorHistory.renameNode(editorKey, node.nodeId, next.length === 0 ? null : next);
    editorHistory.commitTransaction(editorKey);
  };

  const config = node.config;
  const applyConfigEdit = (portName: string, edit: ConfigEdit) => {
    editorHistory.beginTransaction(editorKey);
    editorHistory.updateNodeConfig(editorKey, node.nodeId, editConfig(config, portName, edit));
    editorHistory.commitTransaction(editorKey);
  };

  const inputPorts = descriptor?.inputPorts ?? [];
  const valueFields = descriptor?.valueFields ?? [];
  const defaults = descriptor?.defaults ?? {};

  return (
    <div className="node-inspector" style={{ width }}>
      <div
        className="node-inspector__resize"
        onPointerDown={startResize}
        role="separator"
        aria-orientation="vertical"
        aria-label="Resize inspector"
      />
      <div className="node-inspector__header">
        <EditableName
          value={displayName ?? node.nodeType}
          onCommit={commitName}
          className="node-inspector__name"
          tooltip="Double-click to rename"
          allowEmpty
          editRequestToken={renameFocusToken}
        />
        <div className="node-inspector__meta">
          <span className="node-inspector__type">{node.nodeType}</span>
          {descriptor && <span className="node-inspector__category">{descriptor.category}</span>}
        </div>
      </div>

      <div className="node-inspector__body">
        {nodeIssues.length > 0 && (
          <div className="node-inspector__issues">
            {nodeIssues.map((issue) => (
              <div
                key={`${issue.check}-${issue.key ?? ""}`}
                className="node-inspector__issue"
              >
                <span className="node-inspector__issue-problem">{issue.problem}</span>
                <span className="node-inspector__issue-resolution">{issue.resolution}</span>
              </div>
            ))}
          </div>
        )}
        {!descriptor && <div className="node-inspector__empty">Node type is not registered.</div>}
        {descriptor && inputPorts.length === 0 && valueFields.length === 0 && (
          <div className="node-inspector__empty">This node has no inputs.</div>
        )}

        {inputPorts.map((port) => {
          const view = derivePortView(
            port,
            node.nodeId,
            config,
            edges,
            defaults,
            editingPort === port.name,
          );
          return (
            <PortRow
              key={port.name}
              view={view}
              applyEdit={(edit) => applyConfigEdit(port.name, edit)}
              onToggleEdit={() => setEditingPort(editingPort === port.name ? null : port.name)}
            />
          );
        })}

        {/* A value field is not a port, so it has no edge and no surfacing
            choice: its row is always editable, and an edit writes the graph
            value. */}
        {valueFields.map((field) => (
          <ValueFieldRow
            key={field.name}
            field={field}
            config={config}
            applyEdit={(edit) => applyConfigEdit(field.name, edit)}
          />
        ))}
      </div>
    </div>
  );
}

interface ValueFieldRowProps {
  field: ValueFieldDto;
  config: NodeConfig | null;
  applyEdit: (edit: ConfigEdit) => void;
}

// One value field row. Shows the graph value, falling back to the field's own
// default, and writes the graph value on edit.
function ValueFieldRow({ field, config, applyEdit }: ValueFieldRowProps) {
  const value = Object.prototype.hasOwnProperty.call(config?.values ?? {}, field.name)
    ? config?.values[field.name]
    : field.defaultValue;

  return (
    <div className="node-inspector__port">
      <div className="node-inspector__port-head">
        <span className="node-inspector__port-name">{humanizeName(field.name)}</span>
      </div>
      <div className="node-inspector__port-body">
        {field.typeDefinition ? (
          <FieldWidget
            typeDefinition={field.typeDefinition}
            typeName={field.typeName}
            value={value}
            editing
            onChange={(next) => applyEdit({ kind: "default", value: next })}
          />
        ) : (
          <span className="node-inspector__note">Type is not registered</span>
        )}
      </div>
    </div>
  );
}
