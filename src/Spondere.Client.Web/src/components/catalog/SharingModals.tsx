import { Modal } from '../ui/Modal';

// The two modals every shared-entity action can surface, shared by the
// instance and archetype rows so both behave the same.

// A refusal from the server, shown verbatim. Nothing to decide beyond closing.
export function ShareErrorModal({ error, onClose }: { error: string | null; onClose: () => void }) {
  return (
    <Modal
      open={error !== null}
      onClose={onClose}
      title="Shared catalog"
      message={error ?? ''}
      buttons={[{ label: 'Close', onClick: onClose }]}
    />
  );
}

// Confirm an admin archiving of a shared entity. A refusal (not an admin
// anymore, or the server objected) stays in the dialog so the reason is seen.
export function ArchiveSharedModal({
  open,
  kind,
  name,
  isPending,
  error,
  onCancel,
  onConfirm,
}: {
  open: boolean;
  kind: 'instance' | 'archetype';
  name: string;
  isPending: boolean;
  error: string | null;
  onCancel: () => void;
  onConfirm: () => void;
}) {
  return (
    <Modal
      open={open}
      onClose={onCancel}
      title={`Archive shared ${kind}`}
      buttons={
        error === null
          ? [
              { label: 'Cancel', onClick: onCancel },
              {
                label: isPending ? 'Archiving…' : 'Archive',
                tone: 'danger',
                onClick: onConfirm,
              },
            ]
          : [{ label: 'Close', onClick: onCancel }]
      }
    >
      {error === null ? (
        <p className="modal-message">
          Archive &ldquo;{name}&rdquo; for everyone? It stops appearing in the shared catalog and is moved to the
          shared archive. Private copies made by users are not affected.
        </p>
      ) : (
        <p className="modal-message">{error}</p>
      )}
    </Modal>
  );
}
