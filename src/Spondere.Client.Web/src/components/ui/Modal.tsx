import { useEffect, useId, useRef, type ReactNode } from "react";
import { cx } from "../../lib/cx";
import { Button } from "./Button";

export interface ModalButton {
  label: string;
  // default: a supporting action (Cancel). primary: the committing one.
  // danger: the destructive one.
  tone?: "default" | "primary" | "danger";
  onClick: () => void;
  disabled?: boolean;
}

interface ModalProps {
  open: boolean;
  onClose: () => void;
  title: string;
  // Body: a plain message string, or custom content (children) for richer
  // bodies such as the recovery list. Children win when both are given.
  message?: string;
  children?: ReactNode;
  buttons: ModalButton[];
  // Widen the modal when its action row needs more room (e.g. several buttons).
  wide?: boolean;
  // Extra class for the title, so a caller can restyle its own header.
  titleClassName?: string;
}

// Reusable modal template, built on the native <dialog> element: focus
// trapping, Escape-to-close, and the backdrop come from the platform - no extra
// dependency. The caller supplies the content (title, message) and the actions
// (buttons, in order); the parent owns the open state. Escape and the backdrop
// dismiss via onClose; each button carries its own handler.
//
// The actions use the shared Button primitive: a modal's buttons are the same
// buttons as everywhere else, only their tone differs.
export function Modal({ open, onClose, title, message, children, buttons, wide = false, titleClassName }: ModalProps) {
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
      className={cx("modal", wide && "modal--wide")}
      aria-labelledby={titleId}
      onCancel={(e) => {
        e.preventDefault();
        onClose();
      }}
    >
      <h2 id={titleId} className={cx("modal-title", titleClassName)}>
        {title}
      </h2>
      {children ?? <p className="modal-message">{message}</p>}
      <div className="modal-actions">
        {buttons.map((button) => (
          <Button
            key={button.label}
            variant={button.tone === "default" ? "ghost" : "solid"}
            tone={button.tone === "danger" ? "danger" : button.tone === "primary" ? "primary" : "neutral"}
            onClick={button.onClick}
            disabled={button.disabled}
          >
            {button.label}
          </Button>
        ))}
      </div>
    </dialog>
  );
}
