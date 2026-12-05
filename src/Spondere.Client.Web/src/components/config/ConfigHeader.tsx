import { PromotedBadge } from "../ui/PromotedBadge";
import { EditableName } from "../ui/EditableName";
import { Button } from "../ui/Button";

interface ConfigHeaderProps {
  // Leftmost title naming the config scope ("Instance"). Omitted when the
  // surrounding header already names the scope (the stream viewport header).
  label?: string;
  title: string;
  onSave: () => void;
  saving: boolean;
  dirty: boolean;
  promoted?: boolean;
  // Instance config only: open this instance's archetype editor (find-or-select
  // its viewport tab). Absent for stream config, which has no archetype tab.
  onOpenArchetype?: () => void;
  // Instance config only: rename the instance in place. Absent for stream config,
  // whose title is the (non-editable-here) stream name.
  onRenameTitle?: (next: string) => void;
}

// Header bar shared by both config contexts: label + title on one row at the
// left, the actions at the right. Same visual structure as ViewportHeader. Save is
// disabled while saving or when nothing has changed (dirty). The promoted badge
// shows on the instance config viewport when the instance is on the roster.
// "Open Archetype" (instance config only) opens the archetype editor tab.
// When onRenameTitle is given the title is editable in place;
// otherwise it is static text.
// Unsaved changes are marked on the viewport tab itself (UnsavedDot), not here.
export function ConfigHeader({
  label,
  title,
  onSave,
  saving,
  dirty,
  promoted = false,
  onOpenArchetype,
  onRenameTitle,
}: ConfigHeaderProps) {
  return (
    <div className="config-header">
      {label && (
        <>
          <span className="config-header-title">{label}</span>
          <span className="config-header-divider" />
        </>
      )}
      <div className="config-header-field">
        <span className="config-header-field-label">Config:</span>
        {onRenameTitle ? (
          <EditableName
            value={title}
            onCommit={onRenameTitle}
            className="config-header-name"
            tooltip="Double-click to rename"
          />
        ) : (
          <span className="config-header-name">{title}</span>
        )}
      </div>
      {promoted && <PromotedBadge />}
      <span className="config-header-divider" />
      {onOpenArchetype && (
        <Button variant="ghost" onClick={onOpenArchetype}>
          Open Archetype
        </Button>
      )}
      <Button
        variant="solid"
        tone={dirty ? "primary" : "neutral"}
        onClick={onSave}
        disabled={saving || !dirty}
      >
        {saving ? "Saving…" : "Save"}
      </Button>
    </div>
  );
}
