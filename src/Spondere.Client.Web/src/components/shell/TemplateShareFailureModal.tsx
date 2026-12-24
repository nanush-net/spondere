import { useEffect, useState } from "react";
import { useHubs } from "../../connection/HubContext";
import { useAuthStore } from "../../store/authStore";
import { Modal } from "../ui/Modal";

interface TemplateShareFailure {
  template: string;
  reason: string;
}

// Shown to the admin when the first-run share of the shipped templates fails.
// The bootstrap runs at sign-in, often before any browser is connected, so the
// modal both listens for the push and pulls the pending report on mount; the
// push alone would be missed by a browser that connected later.
export function TemplateShareFailureModal() {
  const role = useAuthStore((s) => s.role);
  const { entity } = useHubs();
  const [failures, setFailures] = useState<TemplateShareFailure[] | null>(null);
  const isAdmin = role === "admin";

  useEffect(() => {
    if (!isAdmin) return;

    let active = true;
    entity
      .invoke<TemplateShareFailure[]>("GetTemplateShareFailures")
      .then((list) => {
        if (active && Array.isArray(list) && list.length > 0) setFailures(list);
      })
      .catch(() => {
        // Nothing to show on a failed pull; the catalog works regardless.
      });

    const handler = (list: TemplateShareFailure[]) => {
      if (!active) return;
      if (Array.isArray(list) && list.length > 0) setFailures(list);
    };
    entity.on("TemplateShareReport", handler);

    return () => {
      active = false;
      entity.off("TemplateShareReport", handler);
    };
  }, [entity, isAdmin]);

  if (!isAdmin || !failures || failures.length === 0) return null;

  const dismiss = () => {
    setFailures(null);
    entity.invoke("DismissTemplateShareFailures").catch(() => {
      // The modal is gone either way; the report may linger until the next dismiss.
    });
  };

  return (
    <Modal
      open
      onClose={dismiss}
      title="Some templates could not be shared"
      wide
      buttons={[{ label: "Share them manually from the catalog", tone: "primary", onClick: dismiss }]}
    >
      <p className="modal-message">
        These shipped templates stayed private because publishing them failed. Everything else was
        shared as usual.
      </p>
      <div className="template-share-failures">
        {failures.map((failure) => (
          <div className="template-share-failures__row" key={failure.template}>
            <span className="template-share-failures__name">{failure.template}</span>
            <span className="template-share-failures__reason">{failure.reason}</span>
          </div>
        ))}
      </div>
    </Modal>
  );
}
