import { MarkdownContent } from "../chat/MarkdownContent";

interface SystemPromptInputProps {
  value: unknown;
  editing: boolean;
  onChange: (value: unknown) => void;
}

// Free-form text input (system prompt). Alpha: free-form only (a pool of
// prompts is future). The Edit/Done toggle lives in the field's label row
// (ConfigField); this component renders either the markdown preview or the
// textarea based on that state. Reuses the chat markdown renderer
// (react-markdown + remark-gfm, no raw HTML).
export function SystemPromptInput({ value, editing, onChange }: SystemPromptInputProps) {
  const text = typeof value === "string" ? value : "";

  if (editing) {
    return (
      <textarea
        className="system-prompt-input"
        rows={6}
        autoFocus
        value={text}
        onChange={(e) => onChange(e.target.value)}
      />
    );
  }

  return (
    <div className="system-prompt-rendered">
      {text.trim().length > 0 ? (
        <MarkdownContent text={text} />
      ) : (
        <span className="system-prompt-empty">No system prompt.</span>
      )}
    </div>
  );
}
