import { useEffect, useState } from "react";
import { useArchetype } from "../../queries/useArchetype";
import { useEditorChecks } from "../../queries/useRunCheck";
import { useDraftAutosave } from "../../queries/useCrashDraft";
import { useEditorStore } from "../../store/editorStore";
import { useValidationStore } from "../../store/validationStore";
import { useHistoryStore } from "../../store/historyStore";
import { editorHistory, useEditorHistory } from "../../lib/editorHistory";
import { ArchetypeEditorHeader } from "./ArchetypeEditorHeader";
import { NodePalette } from "./NodePalette";
import { GraphCanvas } from "./GraphCanvas";
import { NodeInspector } from "./NodeInspector";
import { NodeContextMenu } from "./NodeContextMenu";
import { ValidationReportPanel } from "./ValidationReportPanel";

interface ArchetypeEditorViewportProps {
  archetypeId: string; // the editor key
  // Open the editor for a newly imported archetype (its server-minted id).
  onOpenEditor: (archetypeId: string, name: string) => void;
}

// Archetype editor viewport (outer tab). Fixed flex layout: a header bar, a
// docked palette (left), the canvas filling the rest, and a docked inspector
// (right). Seeds the edit store from the fetched archetype and renders
// from the store, not the query.
export function ArchetypeEditorViewport({ archetypeId, onOpenEditor }: ArchetypeEditorViewportProps) {
  const [paletteVisible, setPaletteVisible] = useState(true);
  const [inspectorVisible, setInspectorVisible] = useState(true); // open by default
  const [draggedType, setDraggedType] = useState<string | null>(null);
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null);
  const [renameFocusToken, setRenameFocusToken] = useState(0);
  const [contextMenu, setContextMenu] = useState<{
    nodeId: string;
    x: number;
    y: number;
  } | null>(null);

  const openEditor = useEditorStore((s) => s.openEditor);

  const { data: archetype } = useArchetype(archetypeId);

  // Real-time checks: the one wiring point watches the document and fires the
  // granular checks on structural changes.
  useEditorChecks(archetypeId);

  // Undo/redo shortcuts for the editor on screen.
  useEditorHistory(archetypeId);

  // Crash draft: debounced local save while dirty.
  useDraftAutosave(archetypeId);

  // Session-scoped cleanup on tab close: undo history and validation issues do
  // not survive the editor (the document itself is dropped by the close guard).
  useEffect(() => {
    return () => {
      useHistoryStore.getState().clear(archetypeId);
      useValidationStore.getState().clearEditor(archetypeId);
    };
  }, [archetypeId]);

  // Seed the store once the fetched archetype is available. openEditor is a
  // no-op when the editor already exists, so a refetch never clobbers unsaved
  // edits.
  useEffect(() => {
    if (archetype) {
      // Reopening a persisted archetype: the editing copy matches the persisted
      // copy, so it opens clean (no dirty dot).
      openEditor(
        archetypeId,
        archetype.name ?? "Untitled",
        archetype.graph,
        archetype.layout,
        archetype.validationHash || null,
        archetype.projections ?? null,
        archetype.controlTriggerBindings ?? null,
        false,
      );
    }
  }, [archetypeId, archetype, openEditor]);

  const handleRename = (nodeId: string) => {
    setSelectedNodeId(nodeId);
    setInspectorVisible(true);
    setRenameFocusToken((token) => token + 1);
  };

  const handleDuplicate = (nodeId: string) => {
    const newId = editorHistory.duplicateNode(archetypeId, nodeId);
    if (newId) setSelectedNodeId(newId);
  };

  const handleDelete = (nodeId: string) => {
    editorHistory.removeNode(archetypeId, nodeId);
    setSelectedNodeId(null);
  };

  return (
    <div className="archetype-editor">
      <ArchetypeEditorHeader
        editorKey={archetypeId}
        paletteVisible={paletteVisible}
        inspectorVisible={inspectorVisible}
        onTogglePalette={() => setPaletteVisible((visible) => !visible)}
        onToggleInspector={() => setInspectorVisible((visible) => !visible)}
        onImported={onOpenEditor}
      />
      <div className="archetype-editor__body">
        <NodePalette visible={paletteVisible} onDragStart={setDraggedType} />
        <GraphCanvas
          editorKey={archetypeId}
          draggedNodeType={draggedType}
          selectedNodeId={selectedNodeId}
          onNodeSelect={setSelectedNodeId}
          onNodeContextMenu={(nodeId, x, y) => setContextMenu({ nodeId, x, y })}
        />
        {inspectorVisible && (
          <NodeInspector
            editorKey={archetypeId}
            nodeId={selectedNodeId}
            renameFocusToken={renameFocusToken}
          />
        )}
      </div>
      <div className="archetype-editor__validation">
        <ValidationReportPanel
          editorKey={archetypeId}
          onSelectNode={(nodeId) => {
            setSelectedNodeId(nodeId);
            setInspectorVisible(true);
          }}
        />
      </div>
      {contextMenu && (
        <NodeContextMenu
          nodeId={contextMenu.nodeId}
          x={contextMenu.x}
          y={contextMenu.y}
          onRename={handleRename}
          onDuplicate={handleDuplicate}
          onDelete={handleDelete}
          onClose={() => setContextMenu(null)}
        />
      )}
    </div>
  );
}
