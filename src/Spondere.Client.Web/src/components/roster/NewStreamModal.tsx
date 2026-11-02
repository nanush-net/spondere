import { useState } from "react";
import { Modal } from "../ui/Modal";
import { useHubs } from "../../connection/HubContext";
import { useProjects } from "../../queries/useProjects";
import { useLastUsedProject } from "../../store/lastUsedProjectStore";
import type { EventStream, Project } from "../../types/wire";

interface NewStreamModalProps {
  open: boolean;
  onClose: () => void;
  // The instance the stream is created on. The roster is agent-first, so the
  // action originates on the instance and the instance is never selected here.
  instanceId: string;
  onCreated: (stream: EventStream) => void;
}

// New stream: which project the work belongs to, and what to call it. The
// instance is implied by where the action was taken.
//
// Built on Modal's children slot rather than InputModal, because this collects
// two values and InputModal collects one. The project select defaults to the
// last project a stream was created in, which is UI-only state and lives in
// sessionStorage.
export function NewStreamModal({ open, onClose, instanceId, onCreated }: NewStreamModalProps) {
  const { roster } = useHubs();
  const { data: projects } = useProjects();
  const lastUsedProjectId = useLastUsedProject((state) => state.projectId);
  const rememberProject = useLastUsedProject((state) => state.remember);

  const [name, setName] = useState("");
  const [projectId, setProjectId] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);

  // The remembered project is only a default, so it counts only while it still
  // exists: a project archived since it was remembered would otherwise preselect
  // a dead id and the create would be rejected with nothing to show for it.
  const rememberedProjectId =
    projects?.some((candidate) => candidate.id === lastUsedProjectId) === true
      ? lastUsedProjectId
      : null;

  // The select's value resolves in this order: what the user picked in this
  // modal, the remembered project while it exists, then the first project. A
  // project list that has not arrived yet leaves the select empty rather than
  // guessing.
  const selectedProjectId = projectId ?? rememberedProjectId ?? projects?.[0]?.id ?? "";
  const canCreate = name.trim().length > 0 && selectedProjectId.length > 0 && !creating;

  const reset = () => {
    setName("");
    setProjectId(null);
    setCreating(false);
    setFailure(null);
  };

  const close = () => {
    reset();
    onClose();
  };

  const create = async () => {
    if (!canCreate) return;

    setCreating(true);
    setFailure(null);
    try {
      const stream = await roster.invoke<EventStream>(
        "CreateStream",
        name.trim(),
        instanceId,
        selectedProjectId,
      );
      rememberProject(selectedProjectId);
      reset();
      onCreated(stream);
    } catch (error) {
      // The modal stays open with the reason, because a rejected create that
      // closes silently reads as a button that does nothing.
      setFailure(error instanceof Error ? error.message : "The stream could not be created.");
    } finally {
      setCreating(false);
    }
  };

  return (
    <Modal
      open={open}
      onClose={close}
      title="New stream"
      buttons={[
        { label: "Cancel", onClick: close },
        { label: "Create", tone: "primary", onClick: () => void create() },
      ]}
    >
      <label className="input-modal-field">
        <span className="input-modal-field__label">Project</span>
        <select
          className="text-input text-input--single"
          value={selectedProjectId}
          onChange={(event) => setProjectId(event.target.value)}
        >
          {(projects ?? []).map((project: Project) => (
            <option key={project.id} value={project.id}>
              {project.name}
            </option>
          ))}
        </select>
      </label>
      <label className="input-modal-field">
        <span className="input-modal-field__label">Stream name</span>
        <input
          className="text-input text-input--single"
          value={name}
          autoFocus
          onChange={(event) => setName(event.target.value)}
          onKeyDown={(event) => {
            if (event.key !== "Enter") return;
            // The dialog closes on submit and hands focus back to the opener.
            // Without this the Enter would activate that opener in the same
            // keystroke and reopen the modal.
            event.preventDefault();
            void create();
          }}
        />
      </label>
      {failure !== null && <span className="input-modal-error">{failure}</span>}
    </Modal>
  );
}
