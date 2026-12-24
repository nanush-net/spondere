import { useEffect, useId, useState } from 'react';
import { Modal } from '../ui/Modal';

// Shown when copying a shared instance to the caller's private catalog. The
// caller chooses whether the copy keeps referencing the shared archetype or
// gets its own private copy of it. A server refusal stays inside the dialog
// so the reason stays next to the choice that produced it.
export interface CopyToPrivateModalProps {
  // The modal is open while this is true. The caller owns the open state.
  open: boolean;
  // Display name of the instance being copied, for the dialog copy.
  instanceName: string;
  // The in-flight copy. Disables the dialog while it runs.
  isPending: boolean;
  // A failure from the copy itself, rendered inside the dialog. Null when
  // there is none. A refusal from the server arrives here verbatim.
  error: string | null;
  onClose: () => void;
  // Confirmed with the caller's archetype choice: true copies the archetype
  // too, false keeps the shared archetype reference.
  onConfirm: (copyArchetype: boolean) => void;
}

export function CopyToPrivateModal({
  open,
  instanceName,
  isPending,
  error,
  onClose,
  onConfirm,
}: CopyToPrivateModalProps) {
  const [copyArchetype, setCopyArchetype] = useState(false);
  const groupName = useId();

  // Each opening starts from the default choice, so a previous choice never
  // leaks into the next copy.
  useEffect(() => {
    if (open) setCopyArchetype(false);
  }, [open]);

  return (
    <Modal
      open={open}
      onClose={onClose}
      title="Copy to private catalog"
      buttons={[
        { label: 'Cancel', onClick: onClose, disabled: isPending },
        {
          label: isPending ? 'Copying…' : 'Copy',
          tone: 'primary',
          onClick: () => onConfirm(copyArchetype),
          disabled: isPending,
        },
      ]}
    >
      <div className="copy-shared-body">
        <p className="modal-message">
          Copy &ldquo;{instanceName}&rdquo; to your private catalog. Pick what happens to the archetype it
          runs:
        </p>
        <label className="copy-shared-option">
          <input
            type="radio"
            name={groupName}
            checked={!copyArchetype}
            onChange={() => setCopyArchetype(false)}
            disabled={isPending}
          />
          <span>
            Keep the shared archetype
            <span className="copy-shared-option-hint">
              The copy runs on the shared archetype, like the original. If its owner changes it, both change.
            </span>
          </span>
        </label>
        <label className="copy-shared-option">
          <input
            type="radio"
            name={groupName}
            checked={copyArchetype}
            onChange={() => setCopyArchetype(true)}
            disabled={isPending}
          />
          <span>
            Also copy the archetype
            <span className="copy-shared-option-hint">
              The copy gets its own private archetype you can edit freely, without affecting the shared one.
            </span>
          </span>
        </label>
        {error && <p className="copy-shared-error" role="alert">{error}</p>}
      </div>
    </Modal>
  );
}
