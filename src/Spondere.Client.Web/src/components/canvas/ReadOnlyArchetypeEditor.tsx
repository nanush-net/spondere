import { useState } from "react";
import { useNavigation } from "../shell/NavigationContext";
import { useCopyArchetypeToPrivate } from "../../queries/useSharing";
import { ArchetypeEditorHeader } from "./ArchetypeEditorHeader";
import { GraphCanvas } from "./GraphCanvas";
import { Modal } from "../ui/Modal";
import type { Archetype } from "../../types/entities";

// The read-only face of a shared archetype the caller may not edit: the stored
// graph on the canvas (pan and zoom only), the archetype name, and a clone
// action. No editing surface, no editor store seeding - the editing session
// never exists for a graph the caller does not own.
export function ReadOnlyArchetypeEditor({ archetype }: { archetype: Archetype }) {
  const { openArchetypeEditor } = useNavigation();
  const clone = useCopyArchetypeToPrivate();
  const [cloneError, setCloneError] = useState<string | null>(null);

  const handleClone = async () => {
    const result = await clone.mutateAsync(archetype.id);
    if (!result.ok) {
      setCloneError(result.error ?? "The archetype could not be cloned.");
      return;
    }
    if (result.value) {
      openArchetypeEditor(result.value.id, result.value.name ?? "Archetype copy");
    }
  };

  return (
    <div className="archetype-editor">
      <ArchetypeEditorHeader
        editorKey={archetype.id}
        readOnly
        fallbackName={archetype.name ?? "Untitled archetype"}
        paletteVisible={false}
        inspectorVisible={false}
        onTogglePalette={() => {}}
        onToggleInspector={() => {}}
        onImported={(id, name) => openArchetypeEditor(id, name)}
        onClone={() => void handleClone()}
        clonePending={clone.isPending}
      />
      <div className="archetype-editor__body">
        <GraphCanvas readOnly graph={archetype.graph} notes={archetype.notes ?? null} />
      </div>
      <Modal
        open={cloneError !== null}
        onClose={() => setCloneError(null)}
        title="Could not clone"
        message={cloneError ?? ""}
        buttons={[{ label: "Close", onClick: () => setCloneError(null) }]}
      />
    </div>
  );
}
