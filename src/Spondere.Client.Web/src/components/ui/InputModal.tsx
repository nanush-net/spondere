import { useState } from "react";
import { Modal } from "./Modal";

interface InputModalProps {
  open: boolean;
  onClose: () => void;
  title: string;
  // The field's own label, shown above the text box.
  label: string;
  // The committing action's label ("Create", "Rename", ...).
  submitLabel: string;
  placeholder?: string;
  // The field's starting value, reapplied every time the modal opens so a
  // cancelled entry never leaks into the next one.
  initialValue?: string;
  // Called with the trimmed value. Never called with an empty one.
  onSubmit: (value: string) => void;
  // A failure from the last submit, shown under the field. Omit when there is none.
  error?: string | null;
}

// Modal for collecting a single short value the user has to supply - a name, an
// identifier - where a confirmation alone cannot do the job.
//
// Built on Modal, so the frame, focus trap, Escape and backdrop stay in one
// place; this owns only the field: the draft, Enter-to-submit, the non-empty
// rule, and the reset on open. The parent owns `open` and decides what a
// submit means, exactly as it does for every other Modal.
export function InputModal({
  open,
  onClose,
  title,
  label,
  submitLabel,
  placeholder,
  initialValue = "",
  onSubmit,
  error = null,
}: InputModalProps) {
  const [draft, setDraft] = useState(initialValue);
  const [wasOpen, setWasOpen] = useState(open);

  // Reset the field as the modal opens: a value typed into a cancelled entry
  // must not reappear in the next one. Done during render rather than in an
  // effect so the dialog's first painted frame already carries the fresh value,
  // and so a changing initialValue never clobbers what is being typed.
  if (open !== wasOpen) {
    setWasOpen(open);
    if (open) setDraft(initialValue);
  }

  // A blank entry is not a name, so it commits nothing and the modal stays
  // open. Modal's buttons carry no disabled state, so the rule lives here.
  const submit = () => {
    const trimmed = draft.trim();
    if (trimmed.length === 0) return;
    onSubmit(trimmed);
  };

  return (
    <Modal
      open={open}
      onClose={onClose}
      title={title}
      buttons={[
        { label: "Cancel", onClick: onClose },
        { label: submitLabel, tone: "primary", onClick: submit },
      ]}
    >
      <label className="input-modal-field">
        <span className="input-modal-field__label">{label}</span>
        <input
          className="text-input text-input--single"
          value={draft}
          placeholder={placeholder}
          autoFocus
          onChange={(event) => setDraft(event.target.value)}
          onKeyDown={(event) => {
            if (event.key !== "Enter") return;
            // The dialog closes on submit and hands focus back to whatever
            // opened it. Without this the Enter's default action would then
            // activate that opener and reopen the modal in the same keystroke.
            event.preventDefault();
            submit();
          }}
        />
      </label>
      {error !== null && <span className="input-modal-error">{error}</span>}
    </Modal>
  );
}
