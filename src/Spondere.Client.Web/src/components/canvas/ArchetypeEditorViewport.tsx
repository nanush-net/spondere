import { useEffect, useState } from "react";
import { useArchetype } from "../../queries/useArchetype";
import { useEditorStore } from "../../store/editorStore";
import { ArchetypeEditorHeader } from "./ArchetypeEditorHeader";
import { NodePalette } from "./NodePalette";
import { GraphCanvas } from "./GraphCanvas";
import { NodeInspector } from "./NodeInspector";
import { NodeContextMenu } from "./NodeContextMenu";

interface ArchetypeEditorViewportProps {
  archetypeId: string; // the editor key
  isNew?: boolean; // true for a new archetype (no saved entity)
}

// Archetype editor viewport (outer tab). Fixed flex layout: a header bar, a
// docked palette (left), the canvas filling the rest, and a docked inspector
// (right, step 10). Seeds the edit store from the fetched archetype (existing)
// or opens an empty editor (new); renders from the store, not the query.
// (D-UI-004, D-UI-020, D-UI-026, D-UI-031.)
export function ArchetypeEditorViewport({ archetypeId, isNew }: ArchetypeEditorViewportProps) {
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
  const openNewEditor = useEditorStore((s) => s.openNewEditor);
  const duplicateNode = useEditorStore((s) => s.duplicateNode);
  const removeNode = useEditorStore((s) => s.removeNode);

  // A new archetype has no entity to fetch; the hook still runs (no enabled
  // flag) and returns null, which is ignored below.
  const { data: archetype } = useArchetype(archetypeId);

  // Seed the store once the source is available. Both opens are no-ops when the
  // editor already exists, so a refetch never clobbers unsaved edits.
  useEffect(() => {
    if (isNew) {
      openNewEditor(archetypeId, "New Archetype");
      return;
    }
    if (archetype) {
      openEditor(archetypeId, archetype.name ?? "Untitled", archetype.graph, archetype.layout);
    }
  }, [isNew, archetypeId, archetype, openEditor, openNewEditor]);

  const handleRename = (nodeId: string) => {
    setSelectedNodeId(nodeId);
    setInspectorVisible(true);
    setRenameFocusToken((token) => token + 1);
  };

  const handleDuplicate = (nodeId: string) => {
    const newId = duplicateNode(archetypeId, nodeId);
    if (newId) setSelectedNodeId(newId);
  };

  const handleDelete = (nodeId: string) => {
    removeNode(archetypeId, nodeId);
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
