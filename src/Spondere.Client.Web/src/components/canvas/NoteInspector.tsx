import { useEditorStore } from "../../store/editorStore";
import { editorHistory } from "../../lib/editorHistory";
import { MarkdownField } from "../ui/MarkdownField";
import { usePanelWidth } from "./usePanelWidth";

export interface NoteInspectorProps {
  editorKey: string;
  noteId: string;
}

// Same dock width behavior as the node inspector; the note inspector shares
// its pane chrome so the two read as one docked surface swapping content.
const NOTE_INSPECTOR_DEFAULT_WIDTH = 380;
const NOTE_INSPECTOR_MIN_WIDTH = 300;
const NOTE_INSPECTOR_MAX_WIDTH = 720;

// Inspector surface for the selected note: the note's markdown, edited with the
// shared MarkdownField, committed once per edit session (Done) and persisted
// through editorHistory.setNoteText. Shown when a note is selected; exactly one
// of NodeInspector / NoteInspector is visible at a time.
export function NoteInspector({ editorKey, noteId }: NoteInspectorProps) {
  const note = useEditorStore((s) =>
    s.editors[editorKey]?.notes.find((n) => n.id === noteId),
  );
  const { width, startResize } = usePanelWidth(
    NOTE_INSPECTOR_DEFAULT_WIDTH,
    NOTE_INSPECTOR_MIN_WIDTH,
    NOTE_INSPECTOR_MAX_WIDTH,
    "left",
  );

  const resizeHandle = (
    <div
      className="node-inspector__resize"
      onPointerDown={startResize}
      role="separator"
      aria-orientation="vertical"
      aria-label="Resize inspector"
    />
  );

  if (!note) {
    return (
      <div className="node-inspector" style={{ width }}>
        {resizeHandle}
        <div className="node-inspector__body">
          <div className="node-inspector__empty">Note not found.</div>
        </div>
      </div>
    );
  }

  return (
    <div className="node-inspector" style={{ width }}>
      {resizeHandle}
      <div className="node-inspector__header">
        <span className="node-inspector__name">Note</span>
        <div className="node-inspector__meta">
          <span className="node-inspector__type">annotation</span>
        </div>
      </div>
      <div className="node-inspector__body">
        <MarkdownField
          value={note.text}
          onCommit={(text) => editorHistory.setNoteText(editorKey, noteId, text)}
          emptyLabel="Empty note."
        />
      </div>
    </div>
  );
}
