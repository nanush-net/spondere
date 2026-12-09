import { useState } from "react";
import { Modal, type ModalButton } from "../ui/Modal";
import { useCrashDrafts, useDeleteDraft, useLoadDraft } from "../../queries/useCrashDraft";
import { useEditorStore } from "../../store/editorStore";
import { useHistoryStore } from "../../store/historyStore";
import type { DraftEntryDto } from "../../types/editor";

// Launch recovery prompt: a draft existing at launch means unsaved
// work existed. Recover loads a draft into the editor (dirty) and opens the
// editor; Discard deletes it. Later dismisses and leaves the drafts in place.
// The body lists the drafts (name + saved time); every button lives in the
// modal's single action row (per-draft Discard/Recover pairs, then Later).
export function CrashDraftRecovery({
  onOpenEditor,
}: {
  onOpenEditor: (archetypeId: string, name: string) => void;
}) {
  const [dismissed, setDismissed] = useState(false);
  const { data: drafts } = useCrashDrafts(!dismissed);
  const deleteDraft = useDeleteDraft();
  const loadDraft = useLoadDraft();

  const entries = drafts ?? [];
  if (dismissed || entries.length === 0) return null;

  const recover = async (entry: DraftEntryDto) => {
    const draft = await loadDraft.mutateAsync(entry.archetypeId);
    if (!draft) return;

    // Recover means the draft wins: the document is overwritten even when the
    // editor is already open, which openEditor would refuse. The recovered state
    // is unsaved (opens dirty) until the author saves, and the draft's
    // last-validated hash restores the badge.
    useEditorStore
      .getState()
      .recoverEditor(
        entry.archetypeId,
        draft.name,
        draft.graph,
        draft.layout,
        draft.lastValidatedHash,
        draft.projections,
        draft.controlTriggerBindings,
        draft.entryNodeId,
        draft.notes ?? null,
      );
    // The undo stack holds closures over the document just replaced, so an undo
    // after recovery would write against the wrong copy.
    useHistoryStore.getState().clear(entry.archetypeId);
    onOpenEditor(entry.archetypeId, draft.name);
    setDismissed(true);
  };

  // One Discard/Recover pair per draft, then Later - all in the modal's single
  // action row. Wider modal so the row fits when there are several drafts.
  const buttons: ModalButton[] = [
    ...entries.flatMap((entry): ModalButton[] => {
      const prefix = entries.length > 1 ? `${entry.name || "Untitled"}: ` : "";
      return [
        { label: `${prefix}Discard`, onClick: () => deleteDraft.mutate(entry.archetypeId) },
        { label: `${prefix}Recover`, tone: "primary", onClick: () => void recover(entry) },
      ];
    }),
    { label: "Later", onClick: () => setDismissed(true) },
  ];

  return (
    <Modal
      open
      wide
      onClose={() => setDismissed(true)}
      title="Recover unsaved work"
      buttons={buttons}
    >
      <div className="crash-recovery">
        <p className="modal-message">
          Unsaved edits were found. Recover them or discard.
        </p>
        {entries.map((entry) => (
          <div className="crash-recovery__row" key={entry.archetypeId}>
            <span className="crash-recovery__name">{entry.name || "Untitled"}</span>
            <span className="crash-recovery__time">
              Saved {new Date(entry.savedAt).toLocaleString()}
            </span>
          </div>
        ))}
      </div>
    </Modal>
  );
}
