import { useState } from "react";
import { Modal, type ModalButton } from "../ui/Modal";
import { useCrashDrafts, useDeleteDraft, useLoadDraft } from "../../queries/useCrashDraft";
import { useEditorStore } from "../../store/editorStore";
import type { DraftEntryDto } from "../../types/wire";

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

    // Seed the editor with the draft content. The recovered state is unsaved
    // (opens dirty) until the author saves. The draft's last-validated hash
    // restores the badge.
    useEditorStore
      .getState()
      .openEditor(
        entry.archetypeId,
        draft.name,
        draft.graph,
        draft.layout,
        draft.lastValidatedHash,
        draft.projections,
        draft.controlTriggerBindings,
        true,
      );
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
