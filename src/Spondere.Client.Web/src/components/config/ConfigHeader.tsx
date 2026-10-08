import { PromotedBadge } from "../ui/PromotedBadge";

interface ConfigHeaderProps {
  title: string;
  onSave: () => void;
  saving: boolean;
  dirty: boolean;
  promoted?: boolean;
}

// Header bar shared by both config contexts: eyebrow + title on the left, Save
// on the right. Same visual structure as ViewportHeader. Save is disabled while
// saving or when nothing has changed (dirty). The promoted badge shows on the
// instance config viewport when the instance is on the roster. Unsaved changes
// are marked on the viewport tab itself (UnsavedDot), not here.
export function ConfigHeader({ title, onSave, saving, dirty, promoted = false }: ConfigHeaderProps) {
  return (
    <div className="config-header">
      <div className="config-header-field">
        <span className="config-header-eyebrow">CONFIG</span>
        <span className="config-header-name">{title}</span>
      </div>
      {promoted && <PromotedBadge />}
      <span className="config-header-divider" />
      <button
        className={`config-header-save${dirty ? " config-header-save--dirty" : ""}`}
        onClick={onSave}
        disabled={saving || !dirty}
      >
        {saving ? "Saving…" : "Save"}
      </button>
    </div>
  );
}
