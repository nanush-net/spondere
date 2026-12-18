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

// The surface a modal blocks. "app" is the whole page: the dialog goes into the
// browser top layer, so nothing outside it takes input. "viewport" is the
// surface that renders the modal: the dialog stays inside that surface, and the
// rest of the UI stays usable.
export type ModalScope = "app" | "viewport";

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
  // Defaults to the whole app: a modal the user opened is the only thing to do.
  // A modal a surface raises on its own (the gate hold) is bounded to that
  // surface instead.
  scope?: ModalScope;
}

// Reusable modal template, built on the native <dialog> element: focus
// handling, Escape-to-close, and the backdrop come from the platform for the
// app scope. The caller supplies the content (title, message) and the actions
// (buttons, in order); the parent owns the open state. Escape and the backdrop
// dismiss via onClose; each button carries its own handler.
//
// The actions use the shared Button primitive: a modal's buttons are the same
// buttons as everywhere else, only their tone differs.
export function Modal({
  open,
  onClose,
  title,
  message,
  children,
  buttons,
  wide = false,
  titleClassName,
  scope = "app",
}: ModalProps) {
  const ref = useRef<HTMLDialogElement>(null);
  const restoreFocusRef = useRef<HTMLElement | null>(null);
  const titleId = useId();
  const contained = scope === "viewport";

  useEffect(() => {
    const dialog = ref.current;
    if (!dialog) return;
    // A contained dialog never enters the top layer: show() opens it in place.
    // showModal() would make the whole page inert from a surface the user may
    // not even be looking at.
    if (open && !dialog.open) {
      if (contained) dialog.show();
      else dialog.showModal();
    } else if (!open && dialog.open) {
      dialog.close();
    }
  }, [open, contained]);

  // The browser moves focus into and out of a top-layer dialog itself. A
  // contained dialog is not in the top layer, so the modal does it: focus goes
  // to the first control on open, and back to the opener when the modal closes
  // or is removed. Tab may leave the modal - the rest of the UI is usable, and
  // the keyboard says the same.
  useEffect(() => {
    if (!contained || !open) return;

    const dialog = ref.current;
    if (!dialog) return;

    restoreFocusRef.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    const firstControl = dialog.querySelector<HTMLElement>("input, textarea, select, button");
    (firstControl ?? dialog).focus();

    return () => {
      const opener = restoreFocusRef.current;
      restoreFocusRef.current = null;
      if (opener?.isConnected) opener.focus();
    };
  }, [contained, open]);

  const dialog = (
    <dialog
      ref={ref}
      className={cx("modal", wide && "modal--wide", contained && "modal--contained")}
      aria-labelledby={titleId}
      // A contained dialog takes focus on open; the element itself is the
      // fallback target when the body has no control.
      tabIndex={contained ? -1 : undefined}
      onCancel={(e) => {
        e.preventDefault();
        onClose();
      }}
      // The dialog renders inline, not in a portal, so without this its clicks
      // bubble into whatever clickable element hosts it (an archetype row opens
      // its editor). Modal clicks never activate what is behind.
      onClick={(e) => e.stopPropagation()}
      // Escape on a contained dialog raises no cancel event, so the modal
      // answers the key itself. The other keys are the surface's business.
      onKeyDown={(e) => {
        if (contained) {
          if (e.key !== "Escape") return;
          e.preventDefault();
          e.stopPropagation();
          onClose();
          return;
        }
        // A non-contained modal owns the keyboard while it is open: keys must
        // not reach ancestors with their own keyboard activation.
        e.stopPropagation();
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

  if (!contained) return dialog;

  return (
    <div className="modal-scope">
      {/* The scoped scrim covers the host surface and nothing else. A click on
          it is the outside click that dismisses - the native backdrop does this
          for an app-scope modal. A modal that refuses dismissal passes a no-op
          onClose, so the click does nothing. */}
      <div className="modal-scrim" aria-hidden="true" onClick={onClose} />
      {dialog}
    </div>
  );
}
