import { useContext, useEffect, useRef, useState, type KeyboardEvent as ReactKeyboardEvent } from "react";
import {
  NodeResizer,
  useStore,
  type Node,
  type NodeProps,
} from "@xyflow/react";
import { Pencil } from "lucide-react";
import type { NoteNodeData } from "../../lib/graphTranslate";
import { editorHistory } from "../../lib/editorHistory";
import { MarkdownContent } from "../chat/MarkdownContent";
import { IconButton } from "../ui/IconButton";
import { CanvasEditorContext } from "./CanvasEditorContext";

// A note on the canvas: a framed, resizable markdown box. No handles, no ports,
// not connectable, no issues - annotation, not computation. The markdown body
// scrolls inside the frame; the frame's size is the persisted size, it never
// auto-grows to fit the text.
//
// Editing: double purpose - the preview is read-only; the pencil (hover) enters
// edit mode. Edit mode swaps in a textarea over the frame: Ctrl/Cmd+Enter or
// clicking away commits (one undo unit via editorHistory), Escape cancels. Text
// lives in local state while editing; the store sees only the committed value.
export function NoteNode({ id, data, selected }: NodeProps<Node<NoteNodeData>>) {
  const editorKey = useContext(CanvasEditorContext);
  // Read-only canvases set nodesDraggable false globally; editing follows.
  const editable = useStore((s) => s.nodesDraggable) && editorKey !== null;

  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState(data.text);
  const editingRef = useRef(false);
  const textareaRef = useRef<HTMLTextAreaElement>(null);

  // Focus the editor when edit mode opens, caret at the end.
  useEffect(() => {
    if (!editing) return;
    const textarea = textareaRef.current;
    if (textarea) {
      textarea.focus();
      textarea.setSelectionRange(textarea.value.length, textarea.value.length);
    }
  }, [editing]);

  // If the note's text changes externally while not editing (inspector edit,
  // undo), the preview is the source of truth - the draft initializes from it
  // on the next edit session.
  const beginEdit = () => {
    setDraft(data.text);
    editingRef.current = true;
    setEditing(true);
  };

  const commit = () => {
    if (!editingRef.current) return;
    editingRef.current = false;
    if (editorKey) editorHistory.setNoteText(editorKey, id, draft);
    setEditing(false);
  };

  const cancel = () => {
    editingRef.current = false;
    setEditing(false);
  };

  const onEditorKeyDown = (event: ReactKeyboardEvent<HTMLTextAreaElement>) => {
    if ((event.metaKey || event.ctrlKey) && event.key === "Enter") {
      event.preventDefault();
      event.stopPropagation();
      commit();
      return;
    }
    if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      cancel();
    }
  };

  return (
    <div className={`note-node${editing ? " note-node--editing" : ""}`}>
      <NodeResizer
        isVisible={editable && selected && !editing}
        minWidth={160}
        minHeight={80}
        color="var(--color-info)"
        onResizeEnd={(_event, params) => {
          if (!editorKey) return;
          editorHistory.resizeNote(editorKey, id, params.x, params.y, params.width, params.height);
        }}
      />
      {editable && !editing && (
        <IconButton
          icon={Pencil}
          tooltip="Edit note"
          tooltipSide="left"
          size={18}
          iconSize={12}
          className="canvas-edit-button nodrag"
          onClick={beginEdit}
        />
      )}
      {editing ? (
        <textarea
          ref={textareaRef}
          className="note-node__editor nodrag nopan nowheel"
          value={draft}
          aria-label="Note text"
          onChange={(event) => setDraft(event.target.value)}
          onKeyDown={onEditorKeyDown}
          onBlur={commit}
        />
      ) : (
        <div className="note-node__body">
          {data.text.trim().length > 0 ? (
            <MarkdownContent text={data.text} />
          ) : (
            <span className="note-node__empty">Empty note. Click the pencil to edit.</span>
          )}
        </div>
      )}
    </div>
  );
}
