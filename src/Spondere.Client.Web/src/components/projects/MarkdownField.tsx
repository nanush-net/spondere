import { useState } from "react";
import { Button } from "../ui/Button";
import { MarkdownContent } from "../chat/MarkdownContent";

interface MarkdownFieldProps {
  value: string;
  // Called with the committed text. The caller writes it to its owning entity.
  onCommit: (text: string) => void;
  // Shown in the rendered state when the text is empty.
  emptyLabel: string;
}

// A markdown field: the rendered preview until the author enters edit mode, then
// a textarea and Done. The toggle belongs to the control, because it is the only
// widget here with two modes.
//
// Same shape as the config surface's markdown member, so an author meets one
// markdown editing pattern wherever it appears.
export function MarkdownField({ value, onCommit, emptyLabel }: MarkdownFieldProps) {
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState(value);

  const beginEdit = () => {
    setDraft(value);
    setEditing(true);
  };

  const commit = () => {
    setEditing(false);
    onCommit(draft);
  };

  return (
    <div className="md-member">
      <div className="md-member__actions">
        <Button
          size="s"
          variant="ghost"
          onClick={() => (editing ? commit() : beginEdit())}
        >
          {editing ? "Done" : "Edit"}
        </Button>
      </div>

      {editing ? (
        <textarea
          className="md-input"
          rows={6}
          autoFocus
          value={draft}
          onChange={(event) => setDraft(event.target.value)}
        />
      ) : (
        <div className="md-input-rendered">
          {value.trim().length > 0 ? (
            <MarkdownContent text={value} />
          ) : (
            <span className="md-input-empty">{emptyLabel}</span>
          )}
        </div>
      )}
    </div>
  );
}
