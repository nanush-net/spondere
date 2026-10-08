import { useEffect, useState } from "react";
import { useArchetype } from "../../queries/useArchetype";
import { useEditorStore } from "../../store/editorStore";
import { ArchetypeEditorHeader } from "./ArchetypeEditorHeader";
import { NodePalette } from "./NodePalette";
import { GraphCanvas } from "./GraphCanvas";

interface ArchetypeEditorViewportProps {
  archetypeId: string; // the editor key
  isNew?: boolean; // true for a new archetype (no saved entity)
}

// Archetype editor viewport (outer tab). Fixed flex layout in step 9: a header
// bar, a docked palette, and the canvas filling the rest. Seeds the edit store
// from the fetched archetype (existing) or opens an empty editor (new); renders
// from the store, not the query. (D-UI-004, D-UI-026, D-UI-031.)
export function ArchetypeEditorViewport({ archetypeId, isNew }: ArchetypeEditorViewportProps) {
  const [paletteVisible, setPaletteVisible] = useState(true);
  const [draggedType, setDraggedType] = useState<string | null>(null);

  const openEditor = useEditorStore((s) => s.openEditor);
  const openNewEditor = useEditorStore((s) => s.openNewEditor);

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

  return (
    <div className="archetype-editor">
      <ArchetypeEditorHeader
        editorKey={archetypeId}
        paletteVisible={paletteVisible}
        onTogglePalette={() => setPaletteVisible((visible) => !visible)}
      />
      <div className="archetype-editor__body">
        <NodePalette visible={paletteVisible} onDragStart={setDraggedType} />
        <GraphCanvas editorKey={archetypeId} draggedNodeType={draggedType} />
      </div>
    </div>
  );
}
