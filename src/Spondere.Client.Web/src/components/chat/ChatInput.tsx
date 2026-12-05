import { useRef, useState, type KeyboardEvent, type PointerEvent as ReactPointerEvent } from "react";
import { FileText, Paperclip, X } from "lucide-react";
import { useHubs } from "../../connection/HubContext";
import { Button } from "../ui/Button";
import { IconButton } from "../ui/IconButton";
import { Tooltip } from "../ui/Tooltip";
import { FileSystemPickerModal } from "../projects/FileSystemPickerModal";
import { useFolderPicker } from "../projects/useFolderPicker";
import { useFilePreview } from "../../queries/useFilePreview";
import { ControlKinds, type FireControlReport } from "../../types/projections";
import type { StreamTotals } from "../../domain/timelineModel";
import { formatStreamTotals } from "../../lib/formatTokens";

interface ChatInputProps {
  streamId: string;
  controlId: string;
  runStatus: string | null;
  // Fired once per accepted send, before the control fires. The chat view
  // uses it to arm a reposition to the new message.
  onSend?: () => void;
  // Stream-wide totals. Null when no iteration reported usage; the
  // footer is hidden.
  streamTotals: StreamTotals | null;
  // The kind the client process resolved for this control's bound trigger.
  // "multimodal-input" shows the attachment affordance; anything else - including
  // undefined while the metadata is loading - renders the text-only input.
  controlKind?: string;
}

const MIN_INPUT_HEIGHT = 56;
const MAX_INPUT_VIEWPORT_FRACTION = 0.6;

interface Attachment {
  path: string;
}

// The file name shown on a chip before (or if) the preview resolves. Display
// only - the client never works out a path from it.
function displayName(path: string): string {
  const segments = path.split(/[\\/]/);
  return segments[segments.length - 1] || path;
}

// One picked file, waiting to be sent: its preview thumbnail (or a file glyph
// for a text file), its name, and a remove button. The preview is built from
// the same bytes the send path reads.
function AttachmentChip({ path, onRemove }: { path: string; onRemove: () => void }) {
  const { data, isError } = useFilePreview(path);
  const preview = data?.preview ?? null;
  const error = isError ? "The file could not be previewed." : (data?.error ?? null);
  const name = preview?.fileName ?? displayName(path);

  return (
    <span className="chat-attachment" title={error ?? path}>
      {preview?.dataUrl ? (
        <img className="chat-attachment-thumb" src={preview.dataUrl} alt={name} />
      ) : (
        <FileText className="chat-attachment-icon" size={16} aria-hidden="true" />
      )}
      <span className={error ? "chat-attachment-name chat-attachment-name--error" : "chat-attachment-name"}>
        {name}
      </span>
      <button
        type="button"
        className="chat-attachment-remove"
        aria-label={`Remove ${name}`}
        onClick={onRemove}
      >
        <X size={12} aria-hidden="true" />
      </button>
    </span>
  );
}

// Chat input: textarea + send/stop. Send fires the projection input control
// with the typed text; the client process resolves the control to its bound
// trigger node and builds the runtime on demand, so the browser sends no node id
// and needs no start call. A control bound to a compound trigger adds an
// attachment button: the picked files ride the fire as paths and are read,
// classified, and stored by the client process, never by the browser. Stop is
// shown while a run is active. Send is disabled while a run is in flight, or
// when there is nothing to send, or when the last send reported a failure the
// author has to fix. The drag handle sizes the textarea the way the pane
// splitters size panes: a 1px hairline with a wide hit area, drag up to grow.
// A null height means the textarea auto-sizes to its content (the default);
// dragging switches to an explicit pixel height, double-clicking the handle
// restores auto sizing.
export function ChatInput({ streamId, controlId, runStatus, onSend, streamTotals, controlKind }: ChatInputProps) {
  const { stream } = useHubs();
  const [text, setText] = useState("");
  const [attachments, setAttachments] = useState<Attachment[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [inputHeight, setInputHeight] = useState<number | null>(null);
  const [dragging, setDragging] = useState(false);
  const textareaRef = useRef<HTMLTextAreaElement>(null);
  const dragStart = useRef<{ pointerY: number; height: number } | null>(null);
  const picker = useFolderPicker();

  const canAttach = controlKind === ControlKinds.MultimodalInput;
  const isRunning = runStatus === "Running";
  const canSend =
    !isRunning &&
    (text.trim().length > 0 || (canAttach && attachments.length > 0));

  const handleAttach = () => {
    void (async () => {
      const choice = await picker.pick({ kind: "file", title: "Attach a file" });
      if (choice) {
        setAttachments((current) =>
          current.some((attachment) => attachment.path === choice.path)
            ? current
            : [...current, { path: choice.path }],
        );
      }
    })();
  };

  const removeAttachment = (path: string) =>
    setAttachments((current) => current.filter((attachment) => attachment.path !== path));

  const handleSend = async () => {
    if (!canSend) return;
    onSend?.();

    const result = canAttach
      ? await stream.invoke<FireControlReport>(
          "FireCompoundControl",
          streamId,
          controlId,
          text,
          attachments.map((attachment) => attachment.path),
        )
      : await stream.invoke<FireControlReport>(
          "FireControl",
          streamId,
          controlId,
          text,
        );

    // An expected failure is data, not an exception: the control did not reach
    // its trigger node, and the author needs to see why.
    if (result.status === "Fired") {
      setError(null);
      setText("");
      setAttachments([]);
      return;
    }

    setError(result.error ?? `The control did not fire (${result.status}).`);
  };

  const handleStop = async () => {
    await stream.invoke("StopRun", streamId);
  };

  const clampHeight = (height: number) =>
    Math.min(Math.max(height, MIN_INPUT_HEIGHT), Math.round(window.innerHeight * MAX_INPUT_VIEWPORT_FRACTION));

  const handleResizeStart = (e: ReactPointerEvent<HTMLDivElement>) => {
    e.preventDefault();
    const current = textareaRef.current?.getBoundingClientRect().height ?? MIN_INPUT_HEIGHT;
    dragStart.current = { pointerY: e.clientY, height: inputHeight ?? current };
    e.currentTarget.setPointerCapture(e.pointerId);
    setDragging(true);
  };

  const handleResizeMove = (e: ReactPointerEvent<HTMLDivElement>) => {
    const drag = dragStart.current;
    if (!drag) return;
    // Dragging up (clientY decreases) grows the input.
    setInputHeight(clampHeight(drag.height + (drag.pointerY - e.clientY)));
  };

  const handleResizeEnd = (e: ReactPointerEvent<HTMLDivElement>) => {
    if (!dragStart.current) return;
    dragStart.current = null;
    setDragging(false);
    e.currentTarget.releasePointerCapture(e.pointerId);
  };

  const handleResizeKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    const current = inputHeight ?? textareaRef.current?.getBoundingClientRect().height ?? MIN_INPUT_HEIGHT;
    if (e.key === "ArrowUp") {
      e.preventDefault();
      setInputHeight(clampHeight(current + 24));
    } else if (e.key === "ArrowDown") {
      e.preventDefault();
      setInputHeight(clampHeight(current - 24));
    }
  };

  // Enter sends; Shift+Enter inserts a newline.
  const handleKeyDown = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === "Enter" && !e.shiftKey) {
      e.preventDefault();
      void handleSend();
    }
  };

  return (
    <>
      <div
        className="chat-input-resize"
        role="separator"
        aria-orientation="horizontal"
        aria-label="Resize message input"
        tabIndex={0}
        data-dragging={dragging || undefined}
        onPointerDown={handleResizeStart}
        onPointerMove={handleResizeMove}
        onPointerUp={handleResizeEnd}
        onKeyDown={handleResizeKeyDown}
        onDoubleClick={() => setInputHeight(null)}
      />
      <div className="chat-input">
        {error !== null && (
          <div className="chat-input-error" role="alert">
            {error}
          </div>
        )}
        {attachments.length > 0 && (
          <div className="chat-attachments">
            {attachments.map((attachment) => (
              <AttachmentChip
                key={attachment.path}
                path={attachment.path}
                onRemove={() => removeAttachment(attachment.path)}
              />
            ))}
          </div>
        )}
        {canAttach && (
          <IconButton
            icon={Paperclip}
            tooltip="Attach a file"
            onClick={handleAttach}
            tooltipSide="top"
            size={36}
            iconSize={20}
          />
        )}
        <textarea
          ref={textareaRef}
          className={inputHeight === null ? "chat-input-field" : "chat-input-field chat-input-field--sized"}
          style={inputHeight === null ? undefined : { height: `${inputHeight}px` }}
          value={text}
          placeholder="Message"
          onChange={(e) => setText(e.target.value)}
          onKeyDown={handleKeyDown}
          rows={1}
        />
        {isRunning ? (
          <Button variant="ghost" tone="danger" onClick={handleStop}>
            Stop
          </Button>
        ) : (
          <Button variant="solid" tone="primary" disabled={!canSend} onClick={handleSend}>
            Send
          </Button>
        )}
        {streamTotals && (
          <Tooltip
            content="Context Window is the conversation size after the last call: its prompt plus its output. Total In is all input tokens sent, minus those served from cache. Total Out is all output tokens generated. Total Cache Hits is the input tokens the provider served from its prefix cache."
            side="top"
          >
            <div className="chat-stream-usage" tabIndex={0}>
              {formatStreamTotals(streamTotals)}
            </div>
          </Tooltip>
        )}
      </div>
      <FileSystemPickerModal
        open={picker.fallbackOpen}
        onClose={picker.closeFallback}
        title="Attach a file"
        mode="file"
        initialPath={picker.fallbackStartPath}
        onSelect={(path) => picker.resolveFallback(path, false)}
      />
    </>
  );
}
