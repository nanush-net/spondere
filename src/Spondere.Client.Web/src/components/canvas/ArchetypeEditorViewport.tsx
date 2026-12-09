import { useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from "react";
import { useArchetype } from "../../queries/useArchetype";
import { useEditorChecks } from "../../queries/useRunCheck";
import { useDraftAutosave } from "../../queries/useCrashDraft";
import { useEditorStore } from "../../store/editorStore";
import { useValidationStore } from "../../store/validationStore";
import { useHistoryStore } from "../../store/historyStore";
import { editorHistory, useEditorHistory } from "../../lib/editorHistory";
import { ArchetypeEditorHeader } from "./ArchetypeEditorHeader";
import { NodePalette } from "./NodePalette";
import { GraphCanvas, type PaneContextMenuInfo } from "./GraphCanvas";
import { NodeInspector } from "./NodeInspector";
import { NoteInspector } from "./NoteInspector";
import { PaneContextMenu } from "./PaneContextMenu";
import { NodeContextMenu } from "./NodeContextMenu";
import { ValidationReportPanel } from "./ValidationReportPanel";
import { useNavigation } from "../shell/NavigationContext";

interface ArchetypeEditorViewportProps {
  archetypeId: string; // the editor key
}

// Validation pane height bounds, and the default it opens at.
const DEFAULT_VALIDATION_HEIGHT = 180;
const MIN_VALIDATION_HEIGHT = 80;
const MAX_VALIDATION_HEIGHT = 480;

// Archetype editor viewport (outer tab). Fixed flex layout: a header bar, a
// docked palette (left), the canvas filling the rest, and a docked inspector
// (right). Seeds the edit store from the fetched archetype and renders
// from the store, not the query.
export function ArchetypeEditorViewport({ archetypeId }: ArchetypeEditorViewportProps) {
  const { openArchetypeEditor } = useNavigation();
  const [paletteVisible, setPaletteVisible] = useState(true);
  const [inspectorVisible, setInspectorVisible] = useState(true); // open by default
  const [validationHeight, setValidationHeight] = useState(DEFAULT_VALIDATION_HEIGHT);
  const validationResizeCleanupRef = useRef<(() => void) | null>(null);
  const [draggedType, setDraggedType] = useState<string | null>(null);
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null);
  const [selectedNoteId, setSelectedNoteId] = useState<string | null>(null);
  const [renameFocusToken, setRenameFocusToken] = useState(0);
  const [contextMenu, setContextMenu] = useState<{
    nodeId: string;
    x: number;
    y: number;
  } | null>(null);
  const [paneMenu, setPaneMenu] = useState<PaneContextMenuInfo | null>(null);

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
        archetype.entryNodeId ?? null,
        false,
        archetype.notes ?? null,
      );
    }
  }, [archetypeId, archetype, openEditor]);

  // Node and note selection are mutually exclusive: selecting one clears the
  // other. Every path that selects a node goes through here.
  const handleNodeSelect = (nodeId: string | null) => {
    setSelectedNodeId(nodeId);
    setSelectedNoteId(null);
  };
  const handleNoteSelect = (noteId: string | null) => {
    setSelectedNoteId(noteId);
    setSelectedNodeId(null);
  };

  const handleAddNote = () => {
    if (!paneMenu) return;
    const noteId = editorHistory.addNote(archetypeId, paneMenu.flowX, paneMenu.flowY);
    setPaneMenu(null);
    setSelectedNodeId(null);
    setSelectedNoteId(noteId);
    setInspectorVisible(true);
  };

  const handleRename = (nodeId: string) => {
    handleNodeSelect(nodeId);
    setInspectorVisible(true);
    setRenameFocusToken((token) => token + 1);
  };

  const handleDuplicate = (nodeId: string) => {
    const newId = editorHistory.duplicateNode(archetypeId, nodeId);
    if (newId) handleNodeSelect(newId);
  };

  const handleDelete = (nodeId: string) => {
    editorHistory.removeNode(archetypeId, nodeId);
    handleNodeSelect(null);
  };

  // Remove any in-flight resize listeners on unmount (tab switch mid-drag).
  useEffect(() => () => validationResizeCleanupRef.current?.(), []);

  // Drag the top edge to resize. Height grows as the pointer moves up, so the
  // delta is the negated vertical travel; clamped to the pane's bounds.
  const startValidationResize = (event: ReactPointerEvent<HTMLDivElement>) => {
    event.preventDefault();
    const startY = event.clientY;
    const startHeight = validationHeight;
    const onMove = (move: PointerEvent) => {
      const next = startHeight + (startY - move.clientY);
      setValidationHeight(Math.min(MAX_VALIDATION_HEIGHT, Math.max(MIN_VALIDATION_HEIGHT, next)));
    };
    const onUp = () => {
      window.removeEventListener("pointermove", onMove);
      window.removeEventListener("pointerup", onUp);
      validationResizeCleanupRef.current = null;
    };
    window.addEventListener("pointermove", onMove);
    window.addEventListener("pointerup", onUp);
    validationResizeCleanupRef.current = onUp;
  };

  return (
    <div className="archetype-editor">
      <ArchetypeEditorHeader
        editorKey={archetypeId}
        paletteVisible={paletteVisible}
        inspectorVisible={inspectorVisible}
        onTogglePalette={() => setPaletteVisible((visible) => !visible)}
        onToggleInspector={() => setInspectorVisible((visible) => !visible)}
        onImported={openArchetypeEditor}
      />
      <div className="archetype-editor__body">
        <NodePalette visible={paletteVisible} onDragStart={setDraggedType} />
        <GraphCanvas
          editorKey={archetypeId}
          draggedNodeType={draggedType}
          selectedNodeId={selectedNodeId}
          onNodeSelect={handleNodeSelect}
          onNodeContextMenu={(nodeId, x, y) => setContextMenu({ nodeId, x, y })}
          selectedNoteId={selectedNoteId}
          onNoteSelect={handleNoteSelect}
          onPaneContextMenu={setPaneMenu}
        />
        {inspectorVisible &&
          (selectedNoteId !== null ? (
            <NoteInspector editorKey={archetypeId} noteId={selectedNoteId} />
          ) : (
            <NodeInspector
              editorKey={archetypeId}
              nodeId={selectedNodeId}
              renameFocusToken={renameFocusToken}
            />
          ))}
      </div>
      <div
        className="archetype-editor__validation"
        style={{ height: validationHeight }}
      >
        <div
          className="archetype-editor__validation-resize"
          onPointerDown={startValidationResize}
          role="separator"
          aria-orientation="horizontal"
          aria-label="Resize validation panel"
        />
        <ValidationReportPanel
          editorKey={archetypeId}
          onSelectNode={(nodeId) => {
            handleNodeSelect(nodeId);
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
      {paneMenu && (
        <PaneContextMenu
          x={paneMenu.x}
          y={paneMenu.y}
          onAddNote={handleAddNote}
          onClose={() => setPaneMenu(null)}
        />
      )}
    </div>
  );
}
