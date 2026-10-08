import { useEffect, useId, useRef } from "react";

interface ModalProps {
  open: boolean;
  onClose: () => void;
  title: string;
  message: string;
  confirmLabel: string;
  onConfirm: () => void;
  cancelLabel?: string;
}

// Reusable modal template, built on the native <dialog> element: focus
// trapping, Escape-to-close, and the backdrop come from the platform - no extra
// dependency. The caller supplies the content (title, message, button labels)
// and the callbacks (onConfirm, onClose); the parent owns the open state.
// Escape and the cancel button both dismiss via onClose.
export function Modal({
  open,
  onClose,
  title,
  message,
  confirmLabel,
  onConfirm,
  cancelLabel = "Cancel",
}: ModalProps) {
  const ref = useRef<HTMLDialogElement>(null);
  const titleId = useId();

  useEffect(() => {
    const dialog = ref.current;
    if (!dialog) return;
    if (open && !dialog.open) dialog.showModal();
    else if (!open && dialog.open) dialog.close();
  }, [open]);

  return (
    <dialog
      ref={ref}
      className="modal"
      aria-labelledby={titleId}
      onCancel={(e) => {
        e.preventDefault();
        onClose();
      }}
    >
      <h2 id={titleId} className="modal-title">
        {title}
      </h2>
      <p className="modal-message">{message}</p>
      <div className="modal-actions">
        <button className="modal-btn" onClick={onClose}>
          {cancelLabel}
        </button>
        <button className="modal-btn modal-btn--confirm" onClick={onConfirm}>
          {confirmLabel}
        </button>
      </div>
    </dialog>
  );
}
