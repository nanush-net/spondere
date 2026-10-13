import { MarkdownContent } from "../chat/MarkdownContent";
import type { SystemPrompt } from "../../types/wire";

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
  const text = readText(value);

  if (editing) {
    return (
      <textarea
        className="md-input"
        rows={6}
        autoFocus
        value={text}
        onChange={(e) => onChange({ text: e.target.value })}
      />
    );
  }

  return (
    <div className="md-input-rendered">
      {text.trim().length > 0 ? (
        <MarkdownContent text={text} />
      ) : (
        <span className="md-input-empty">No system prompt.</span>
      )}
    </div>
  );
}

// Reads the prompt text from the C# SystemPrompt's serialized shape
// ({ text }). The profile value is stored verbatim, so its key must match
// the C# contract (ConfigResolver reads the record).
function readText(value: unknown): string {
  if (value && typeof value === "object" && "text" in value) {
    const text = (value as SystemPrompt).text;
    return typeof text === "string" ? text : "";
  }
  return "";
}
