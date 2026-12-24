import { useCallback, useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from "react";
import { useArchetype } from "../../queries/useArchetype";
import { useEditorChecks } from "../../queries/useRunCheck";
import { useDraftAutosave } from "../../queries/useCrashDraft";
import { useEditorStore } from "../../store/editorStore";
import { useValidationStore } from "../../store/validationStore";
import { useHistoryStore } from "../../store/historyStore";
import { editorHistory, useEditorHistory } from "../../lib/editorHistory";
import {
  PASTE_OFFSET,
  buildClipboardPayload,
  copyToClipboard,
  hasClipboard,
  nextPasteOffset,
  readClipboard,
  type ClipboardPayload,
} from "../../lib/editorClipboard";
import { ArchetypeEditorHeader } from "./ArchetypeEditorHeader";
import { ReadOnlyArchetypeEditor } from "./ReadOnlyArchetypeEditor";
import { edgeKey, waypointNodeId } from "../../lib/graphTranslate";
import type { Archetype } from "../../types/entities";
import { NodePalette } from "./NodePalette";
import { GraphCanvas, type CanvasSelection, type PaneContextMenuInfo } from "./GraphCanvas";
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

// A fresh empty selection. Factories are used so no shared reference is ever
// written into state.
function emptySelection(): CanvasSelection {
  return { nodeIds: [], noteIds: [], waypoints: [] };
}

function singleNodeSelection(nodeId: string): CanvasSelection {
  return { nodeIds: [nodeId], noteIds: [], waypoints: [] };
}

function singleNoteSelection(noteId: string): CanvasSelection {
  return { nodeIds: [], noteIds: [noteId], waypoints: [] };
}

// Order-insensitive: React Flow reports the selection in its own internal
// order, which can change between emissions; comparing as sets avoids
// treating a reordered-but-identical selection as a change.
function sameSelection(a: CanvasSelection, b: CanvasSelection): boolean {
  if (a.nodeIds.length !== b.nodeIds.length || a.noteIds.length !== b.noteIds.length) {
    return false;
  }
  if (a.waypoints.length !== b.waypoints.length) return false;
  const nodeIds = new Set(a.nodeIds);
  const noteIds = new Set(a.noteIds);
  if (!b.nodeIds.every((id) => nodeIds.has(id)) || !b.noteIds.every((id) => noteIds.has(id))) {
    return false;
  }
  const waypointKeys = new Set(a.waypoints.map((ref) => waypointNodeId(ref.edgeId, ref.index)));
  return b.waypoints.every((ref) => waypointKeys.has(waypointNodeId(ref.edgeId, ref.index)));
}

// Archetype editor viewport (outer tab). A shared archetype the caller may not
// edit opens read-only instead of seeding an editing session: the canvas
// renders the stored graph and the header offers a clone into the caller's
// private catalog.
export function ArchetypeEditorViewport({ archetypeId }: ArchetypeEditorViewportProps) {
  const { data: archetype } = useArchetype(archetypeId);

  if (archetype && archetype.canEdit === false) {
    return <ReadOnlyArchetypeEditor archetype={archetype} />;
  }

  return <EditableArchetypeEditor archetypeId={archetypeId} archetype={archetype ?? null} />;
}

// The editing viewport. Fixed flex layout: a header bar, a docked palette
// (left), the canvas filling the rest, and a docked inspector (right). Seeds
// the edit store from the fetched archetype and renders from the store, not
// the query.
function EditableArchetypeEditor({
  archetypeId,
  archetype,
}: {
  archetypeId: string;
  archetype: Archetype | null;
}) {
  const { openArchetypeEditor } = useNavigation();
  const [paletteVisible, setPaletteVisible] = useState(true);
  const [inspectorVisible, setInspectorVisible] = useState(true); // open by default
  const [validationHeight, setValidationHeight] = useState(DEFAULT_VALIDATION_HEIGHT);
  const validationResizeCleanupRef = useRef<(() => void) | null>(null);
  const [draggedType, setDraggedType] = useState<string | null>(null);
  // The canvas selection, owned here and fed to the canvas as the single
  // source of truth: React Flow reports changes via onSelectionChange, the
  // canvas renders from this state. Inspector selection derives from it.
  const [selection, setSelection] = useState<CanvasSelection>(() => emptySelection());
  const selectedNoteId =
    selection.noteIds.length === 1 && selection.nodeIds.length === 0
      ? selection.noteIds[0]
      : null;
  const selectedNodeId =
    selectedNoteId === null && selection.nodeIds.length === 1 ? selection.nodeIds[0] : null;
  const [renameFocusToken, setRenameFocusToken] = useState(0);
  // nodeId null = opened from the multi-selection wrapper; actions then
  // apply to the whole selection (Rename disabled - it is single-node).
  const [contextMenu, setContextMenu] = useState<{
    nodeId: string | null;
    x: number;
    y: number;
  } | null>(null);
  const [paneMenu, setPaneMenu] = useState<PaneContextMenuInfo | null>(null);

  const openEditor = useEditorStore((s) => s.openEditor);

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

  // Selection self-heal: drop selected ids that no longer exist (undo of a
  // paste, a delete through some other path). Keyed on the membership lists so
  // this only runs when the membership actually changed, not on every edit.
  // Waypoint refs are checked against the edge list (edge gone, or index past
  // the end after a removal); a shift that keeps both the edge and the index in
  // range is not detectable here, which is why route edits drop waypoint refs
  // at the source instead.
  const nodeKey = useEditorStore((s) =>
    (s.editors[archetypeId]?.nodes ?? []).map((n) => n.nodeId).join(","),
  );
  const noteKey = useEditorStore((s) =>
    (s.editors[archetypeId]?.notes ?? []).map((n) => n.id).join(","),
  );
  const edgeKeyStr = useEditorStore((s) =>
    (s.editors[archetypeId]?.edges ?? [])
      .map((e) => `${edgeKey(e)}:${e.waypoints.length}`)
      .join("|"),
  );
  useEffect(() => {
    const doc = useEditorStore.getState().editors[archetypeId];
    if (!doc) return;
    const nodeIds = new Set(doc.nodes.map((n) => n.nodeId));
    const noteIds = new Set(doc.notes.map((n) => n.id));
    const waypointCountByEdge = new Map(doc.edges.map((e) => [edgeKey(e), e.waypoints.length]));
    setSelection((prev) => {
      const nextNodeIds = prev.nodeIds.filter((id) => nodeIds.has(id));
      const nextNoteIds = prev.noteIds.filter((id) => noteIds.has(id));
      const nextWaypoints = prev.waypoints.filter((ref) => {
        const count = waypointCountByEdge.get(ref.edgeId);
        return count !== undefined && ref.index < count;
      });
      if (
        nextNodeIds.length === prev.nodeIds.length &&
        nextNoteIds.length === prev.noteIds.length &&
        nextWaypoints.length === prev.waypoints.length
      ) {
        return prev;
      }
      return { nodeIds: nextNodeIds, noteIds: nextNoteIds, waypoints: nextWaypoints };
    });
  }, [nodeKey, noteKey, edgeKeyStr, archetypeId]);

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

  // React Flow selection (marquee or clicks), owned here: the canvas renders
  // from this state and reports changes through onSelectionChange.
  const handleSelectionChange = useCallback(
    (next: CanvasSelection) => {
      setSelection((prev) => (sameSelection(prev, next) ? prev : next));
    },
    [],
  );

  // Right-click on the selection wrapper (React Flow routes it here instead
  // of to onNodeContextMenu). A single-node selection behaves like a node
  // right-click; anything bigger opens the menu with Rename disabled. An
  // empty selection has nothing to act on - no menu.
  const handleSelectionContextMenu = (info: { x: number; y: number }) => {
    if (selection.nodeIds.length + selection.noteIds.length === 0) return;
    const singleNodeId =
      selection.nodeIds.length === 1 && selection.noteIds.length === 0
        ? selection.nodeIds[0]
        : null;
    setContextMenu({ nodeId: singleNodeId, x: info.x, y: info.y });
  };

  // The set the context menu acts on: the whole selection when the
  // right-clicked node belongs to it (notes included), otherwise just that
  // node. This is what makes every menu action work on a multi-selection.
  // Waypoint refs ride along untouched; menu actions don't apply to them.
  const actionSet = (clickedNodeId: string): CanvasSelection => {
    const inSelection = selection.nodeIds.includes(clickedNodeId);
    if (inSelection && selection.nodeIds.length + selection.noteIds.length > 1) {
      return selection;
    }
    return singleNodeSelection(clickedNodeId);
  };

  // The set a menu action applies to: the selection when no nodeId is given
  // (selection menu), otherwise the action set for that node.
  const menuSet = (nodeId?: string | null) =>
    nodeId != null ? actionSet(nodeId) : selection;

  // Copy the action set. An empty set copies nothing and leaves the clipboard
  // untouched.
  const handleCopy = (nodeId?: string | null) => {
    const doc = useEditorStore.getState().editors[archetypeId];
    if (!doc) return;
    const { nodeIds, noteIds } = menuSet(nodeId);
    if (nodeIds.length === 0 && noteIds.length === 0) return;
    copyToClipboard(buildClipboardPayload(doc, nodeIds, noteIds));
  };

  // Paste the payload at (dx, dy) and select what it created.
  const pastePayload = (payload: ClipboardPayload, dx: number, dy: number) => {
    const created = editorHistory.pasteSelection(archetypeId, payload, dx, dy);
    setSelection({
      nodeIds: created.nodes.map((n) => n.nodeId),
      noteIds: created.notes.map((n) => n.id),
      waypoints: [],
    });
  };

  // Paste at the pane-menu click point when given, else at the keyboard-paste
  // offset. The payload anchors its top-left at the anchor point.
  const handlePaste = (anchor?: { flowX: number; flowY: number }) => {
    const payload = readClipboard();
    if (!payload) return;
    let dx: number;
    let dy: number;
    if (anchor) {
      const xs = [...payload.nodes.map((n) => n.x), ...payload.notes.map((n) => n.x)];
      const ys = [...payload.nodes.map((n) => n.y), ...payload.notes.map((n) => n.y)];
      dx = anchor.flowX - Math.min(...xs);
      dy = anchor.flowY - Math.min(...ys);
    } else {
      ({ dx, dy } = nextPasteOffset());
    }
    pastePayload(payload, dx, dy);
  };

  // Ctrl/Cmd+C / Ctrl/Cmd+V drive the clipboard. Same input-field guard as
  // undo: inside an editable element the keys belong to the field. No dep
  // array: the guard reads refs and store getters, and re-subscribing each
  // render closes over fresh handlers without stale-state risk.
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (!(event.ctrlKey || event.metaKey)) return;
      const target = event.target as HTMLElement | null;
      if (
        target &&
        (target.tagName === "INPUT" ||
          target.tagName === "TEXTAREA" ||
          target.isContentEditable ||
          target.closest("[contenteditable]"))
      ) {
        return;
      }
      const key = event.key.toLowerCase();
      if (key === "c") {
        event.preventDefault();
        handleCopy();
      } else if (key === "v") {
        event.preventDefault();
        handlePaste();
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  });

  const handleAddNote = () => {
    if (!paneMenu) return;
    const noteId = editorHistory.addNote(archetypeId, paneMenu.flowX, paneMenu.flowY);
    setPaneMenu(null);
    setSelection(singleNoteSelection(noteId));
    setInspectorVisible(true);
  };

  const handleRename = (nodeId: string) => {
    setSelection(singleNodeSelection(nodeId));
    setInspectorVisible(true);
    setRenameFocusToken((token) => token + 1);
  };

  // Duplicate is a paste of the action set at the standard offset - same
  // internal-edge remapping and one undo unit.
  const handleDuplicate = (nodeId?: string | null) => {
    const doc = useEditorStore.getState().editors[archetypeId];
    if (!doc) return;
    const { nodeIds, noteIds } = menuSet(nodeId);
    if (nodeIds.length === 0 && noteIds.length === 0) return;
    pastePayload(buildClipboardPayload(doc, nodeIds, noteIds), PASTE_OFFSET, PASTE_OFFSET);
  };

  const handleDelete = (nodeId?: string | null) => {
    const { nodeIds, noteIds } = menuSet(nodeId);
    if (nodeIds.length === 0 && noteIds.length === 0) return;
    editorHistory.removeSelection(archetypeId, nodeIds, noteIds);
    setSelection(emptySelection());
  };

  const isMultiSelection = (set: { nodeIds: string[]; noteIds: string[] }) =>
    set.nodeIds.length + set.noteIds.length > 1;
  // Rename is single-node only: disabled for the selection menu (no target
  // node) and whenever the menu's action set covers more than one item.
  const renameDisabled = contextMenu !== null && isMultiSelection(menuSet(contextMenu.nodeId));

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
          selection={selection}
          onNodeContextMenu={(nodeId, x, y) => setContextMenu({ nodeId, x, y })}
          onPaneContextMenu={setPaneMenu}
          onSelectionChange={handleSelectionChange}
          onSelectionContextMenu={handleSelectionContextMenu}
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
            setSelection(singleNodeSelection(nodeId));
            setInspectorVisible(true);
          }}
        />
      </div>
      {contextMenu && (
        <NodeContextMenu
          x={contextMenu.x}
          y={contextMenu.y}
          onRename={() => contextMenu.nodeId && handleRename(contextMenu.nodeId)}
          onCopy={() => handleCopy(contextMenu.nodeId)}
          onDuplicate={() => handleDuplicate(contextMenu.nodeId)}
          onDelete={() => handleDelete(contextMenu.nodeId)}
          renameDisabled={renameDisabled}
          onClose={() => setContextMenu(null)}
        />
      )}
      {paneMenu && (
        <PaneContextMenu
          x={paneMenu.x}
          y={paneMenu.y}
          onAddNote={handleAddNote}
          onPaste={() => handlePaste({ flowX: paneMenu.flowX, flowY: paneMenu.flowY })}
          pasteEnabled={hasClipboard()}
          onClose={() => setPaneMenu(null)}
        />
      )}
    </div>
  );
}
