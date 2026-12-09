import { createContext, useContext } from "react";
import {
  NodeResizer,
  useStore,
  type Node,
  type NodeProps,
} from "@xyflow/react";
import type { NoteNodeData } from "../../lib/graphTranslate";
import { editorHistory } from "../../lib/editorHistory";
import { MarkdownContent } from "../chat/MarkdownContent";

// The editor this note belongs to, provided by the canvas. Null on the
// read-only live canvas, which disables the resize handles and history wiring.
export const NoteEditorContext = createContext<string | null>(null);

// A note on the canvas: a framed, resizable markdown box. No handles, no ports,
// not connectable, no issues - annotation, not computation. The markdown body
// scrolls inside the frame; the frame's size is the persisted size, it never
// auto-grows to fit the text.
export function NoteNode({ id, data, selected }: NodeProps<Node<NoteNodeData>>) {
  const editorKey = useContext(NoteEditorContext);
  // Read-only canvases set nodesDraggable false globally; the resizer follows.
  const editable = useStore((s) => s.nodesDraggable) && editorKey !== null;

  return (
    <div className="note-node">
      <NodeResizer
        isVisible={editable && selected}
        minWidth={160}
        minHeight={80}
        color="var(--color-info)"
        onResizeEnd={(_event, params) => {
          if (!editorKey) return;
          editorHistory.resizeNote(editorKey, id, params.x, params.y, params.width, params.height);
        }}
      />
      <div className="note-node__body">
        {data.text.trim().length > 0 ? (
          <MarkdownContent text={data.text} />
        ) : (
          <span className="note-node__empty">Empty note</span>
        )}
      </div>
    </div>
  );
}
