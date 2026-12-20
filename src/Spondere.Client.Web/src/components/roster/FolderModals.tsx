import { useEffect, useState } from "react";
import { Modal } from "../ui/Modal";
import { InputModal } from "../ui/InputModal";
import { useHubs } from "../../connection/HubContext";
import { validateFolderName } from "../../lib/streamFolders";
import type { EventStream, Instance } from "../../types/entities";

// Create a folder in the instance's registry. The registry write rides the
// InstanceUpdated push, so every open surface refreshes on its own.
export function NewFolderModal({
  open,
  onClose,
  instanceId,
  folders,
}: {
  open: boolean;
  onClose: () => void;
  instanceId: string;
  folders: string[];
}) {
  const { entity } = useHubs();
  const [error, setError] = useState<string | null>(null);

  const submit = async (name: string) => {
    const problem = validateFolderName(name, folders);
    if (problem) {
      setError(problem);
      return;
    }
    try {
      await entity.invoke("AddStreamFolder", instanceId, name);
      setError(null);
      onClose();
    } catch {
      setError("The folder could not be created.");
    }
  };

  return (
    <InputModal
      open={open}
      onClose={onClose}
      title="New folder"
      label="Folder name"
      submitLabel="Create"
      placeholder="Research"
      onSubmit={(name) => void submit(name)}
      error={error}
    />
  );
}

// Delete a folder. A folder with streams asks what to do with them - archive
// them or move them out (unfiled) - before the registry entry goes. The
// registry entry is removed only once no stream references the folder.
export function DeleteFolderModal({
  open,
  onClose,
  instanceId,
  folder,
  streams,
}: {
  open: boolean;
  onClose: () => void;
  instanceId: string;
  folder: string;
  streams: EventStream[];
}) {
  const { entity } = useHubs();
  const [busy, setBusy] = useState(false);
  const [failedNames, setFailedNames] = useState<string[] | null>(null);
  const [removeFailed, setRemoveFailed] = useState(false);

  useEffect(() => {
    if (open) {
      setBusy(false);
      setFailedNames(null);
      setRemoveFailed(false);
    }
  }, [open]);

  const close = () => {
    setFailedNames(null);
    setRemoveFailed(false);
    onClose();
  };

  const filed = streams.filter((s) => s.folder === folder);
  const failed = failedNames ?? [];

  // Applies the chosen disposition to every stream in the folder, then removes
  // the registry entry. Per-stream failure is isolated; the folder is kept
  // while any stream still references it.
  const resolve = async (mode: "archive" | "unfile") => {
    setBusy(true);
    setFailedNames(null);
    setRemoveFailed(false);

    const failedStreams: string[] = [];
    for (const stream of filed) {
      try {
        if (mode === "archive") await entity.invoke("ArchiveStream", stream.id);
        else await entity.invoke("SetStreamFolder", stream.id, null);
      } catch {
        failedStreams.push(stream.name);
      }
    }

    if (failedStreams.length > 0) {
      setFailedNames(failedStreams);
      setBusy(false);
      return;
    }

    const removed = await entity
      .invoke<Instance | null>("RemoveStreamFolder", instanceId, folder)
      .catch(() => null);
    if (removed === null) {
      setRemoveFailed(true);
      setBusy(false);
      return;
    }
    close();
  };

  const removeEmpty = async () => {
    setBusy(true);
    setRemoveFailed(false);
    const removed = await entity
      .invoke<Instance | null>("RemoveStreamFolder", instanceId, folder)
      .catch(() => null);
    setBusy(false);
    if (removed === null) {
      setRemoveFailed(true);
      return;
    }
    close();
  };

  if (filed.length === 0 && failed.length === 0 && !removeFailed) {
    return (
      <Modal
        open={open}
        onClose={close}
        title="Delete folder"
        message={`Delete the empty folder "${folder}"?`}
        buttons={[
          { label: "Cancel", onClick: close, disabled: busy },
          { label: "Delete", tone: "danger", onClick: () => void removeEmpty(), disabled: busy },
        ]}
      />
    );
  }

  return (
    <Modal
      open={open}
      onClose={close}
      title={`Delete folder "${folder}"`}
      buttons={
        failed.length > 0
          ? [{ label: "Close", onClick: close }]
          : [
              { label: "Cancel", onClick: close, disabled: busy },
              { label: "Move out", onClick: () => void resolve("unfile"), disabled: busy },
              { label: "Archive streams", tone: "danger", onClick: () => void resolve("archive"), disabled: busy },
            ]
      }
    >
      {failed.length === 0 ? (
        <p className="folder-modal-note">
          {filed.length} {filed.length === 1 ? "stream is" : "streams are"} filed here. Archive
          them, or move them back to unfiled. Tapes are kept either way.
        </p>
      ) : (
        <div className="folder-modal-note">
          <p>The folder was kept. These streams could not be moved:</p>
          <ul>
            {failed.map((name) => (
              <li key={name}>{name}</li>
            ))}
          </ul>
        </div>
      )}
      {removeFailed && (
        <p className="folder-modal-note">The streams moved, but the folder could not be removed. It may still be referenced.</p>
      )}
    </Modal>
  );
}
