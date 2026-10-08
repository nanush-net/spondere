interface ConfigHeaderProps {
  title: string;
  onSave: () => void;
  saving: boolean;
  dirty: boolean;
}

// Header bar shared by both config contexts: eyebrow + title on the left, Save
// on the right. Same visual structure as ViewportHeader. Save is disabled while
// saving or when nothing has changed (dirty).
export function ConfigHeader({ title, onSave, saving, dirty }: ConfigHeaderProps) {
  return (
    <div className="config-header">
      <div className="config-header-field">
        <span className="config-header-eyebrow">CONFIG</span>
        <span className="config-header-name">{title}</span>
      </div>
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
