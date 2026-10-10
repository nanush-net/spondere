import { useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from "react";
import { useEditorStore } from "../../store/editorStore";
import { useNodeDescriptors } from "../../queries/useNodeDescriptors";
import { derivePortView, editConfig, PortRow, type ConfigEdit } from "./NodeInspectorPortRow";
import type { NodeDescriptorDto } from "../../types/wire";

interface NodeInspectorProps {
  editorKey: string;
  nodeId: string | null; // null -> empty state
  renameFocusToken: number; // increment to enter display-name edit mode
}

// Docked width bounds. The pane drags by its left edge (the resize handle sits
// on the border, so dragging right shrinks and left grows).
const INSPECTOR_DEFAULT_WIDTH = 280;
const INSPECTOR_MIN_WIDTH = 220;
const INSPECTOR_MAX_WIDTH = 560;

// Node inspector (D-UI-020): the archetype authoring surface, docked in the
// editor viewport. Shows the selected node's full input set with its current
// state and lets the author edit display name and L2 surfacing choices. Emits
// intents to the edit store (D-UI-026); never mutates the graph directly.
// The per-port row lives in NodeInspectorPortRow.
export function NodeInspector({ editorKey, nodeId, renameFocusToken }: NodeInspectorProps) {
  const editorDoc = useEditorStore((s) => s.editors[editorKey]);
  const renameNode = useEditorStore((s) => s.renameNode);
  const updateNodeConfig = useEditorStore((s) => s.updateNodeConfig);
  const { data: descriptors } = useNodeDescriptors();

  const descriptorMap = new Map<string, NodeDescriptorDto>();
  for (const d of descriptors ?? []) descriptorMap.set(d.nodeType, d);

  const node = editorDoc?.nodes.find((n) => n.nodeId === nodeId) ?? null;
  const descriptor = node ? descriptorMap.get(node.nodeType) ?? null : null;
  const edges = editorDoc?.edges ?? [];

  const displayName = node?.displayName ?? null;

  const [editingName, setEditingName] = useState(false);
  const [draftName, setDraftName] = useState("");
  const [editingPort, setEditingPort] = useState<string | null>(null);
  const [fixingPort, setFixingPort] = useState<string | null>(null);
  const [width, setWidth] = useState(INSPECTOR_DEFAULT_WIDTH);
  const lastTokenRef = useRef(0);
  const resizeCleanupRef = useRef<(() => void) | null>(null);

  // Reset transient edit state when the selection changes.
  useEffect(() => {
    setEditingName(false);
    setEditingPort(null);
    setFixingPort(null);
  }, [nodeId]);

  // Context-menu Rename: enter name edit mode when the token advances. A token
  // already > 0 on mount (inspector opened by Rename) also enters edit mode.
  useEffect(() => {
    if (renameFocusToken > lastTokenRef.current) {
      lastTokenRef.current = renameFocusToken;
      setDraftName(displayName ?? "");
      setEditingName(true);
    }
  }, [renameFocusToken, displayName]);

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

  const commitName = () => {
    setEditingName(false);
    const trimmed = draftName.trim();
    const next = trimmed.length === 0 ? null : trimmed;
    if (next === displayName) return;
    renameNode(editorKey, node.nodeId, next);
  };

  const config = node.config;
  const applyConfigEdit = (portName: string, edit: ConfigEdit) =>
    updateNodeConfig(editorKey, node.nodeId, editConfig(config, portName, edit));

  const inputPorts = descriptor?.inputPorts ?? [];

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
        {editingName ? (
          <input
            className="node-inspector__name-input"
            value={draftName}
            autoFocus
            onChange={(e) => setDraftName(e.target.value)}
            onBlur={commitName}
            onKeyDown={(e) => {
              if (e.key === "Enter") commitName();
              else if (e.key === "Escape") setEditingName(false);
            }}
          />
        ) : (
          <span
            className="node-inspector__name"
            onDoubleClick={() => {
              setDraftName(displayName ?? "");
              setEditingName(true);
            }}
            title="Double-click to rename"
          >
            {displayName ?? node.nodeType}
          </span>
        )}
        <div className="node-inspector__meta">
          <span className="node-inspector__type">{node.nodeType}</span>
          {descriptor && <span className="node-inspector__category">{descriptor.category}</span>}
        </div>
      </div>

      <div className="node-inspector__body">
        {!descriptor && <div className="node-inspector__empty">Node type is not registered.</div>}
        {descriptor && inputPorts.length === 0 && (
          <div className="node-inspector__empty">This node has no inputs.</div>
        )}

        {inputPorts.map((port) => {
          const view = derivePortView(
            port,
            node.nodeId,
            config,
            edges,
            editingPort === port.name,
            fixingPort === port.name,
          );
          return (
            <PortRow
              key={port.name}
              view={view}
              applyEdit={(edit) => applyConfigEdit(port.name, edit)}
              onSurface={() => {
                setFixingPort(null);
                applyConfigEdit(port.name, { kind: "surface" });
              }}
              onStartFix={() => setFixingPort(port.name)}
              onToggleEdit={() => setEditingPort(editingPort === port.name ? null : port.name)}
            />
          );
        })}
      </div>
    </div>
  );
}
