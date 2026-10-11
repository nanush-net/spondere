import { Modal } from "../ui/Modal";
import type { TabCloseTarget } from "../../lib/closeGuard";

interface UnsavedCloseModalProps {
  target: TabCloseTarget | null;
  saving: boolean;
  onSave: () => void;
  onDiscard: () => void;
  onCancel: () => void;
}

// The unsaved-close prompt (D-UI-029): shown when a tab with pending changes is
// closed. Save persists then closes; Discard closes and drops the changes;
// Cancel aborts. The message is per surface; the actions are owned by the
// caller (the close guard host).
export function UnsavedCloseModal({
  target,
  saving,
  onSave,
  onDiscard,
  onCancel,
}: UnsavedCloseModalProps) {
  return (
    <Modal
      open={target !== null}
      onClose={onCancel}
      title="Unsaved changes"
      message={
        target?.kind === "archetype"
          ? "This archetype has unsaved changes. Save before closing?"
          : "This configuration has unsaved changes. Save before closing?"
      }
      buttons={[
        { label: "Cancel", onClick: onCancel },
        { label: "Discard", tone: "danger", onClick: onDiscard },
        { label: saving ? "Saving…" : "Save", tone: "primary", onClick: onSave },
      ]}
    />
  );
}
