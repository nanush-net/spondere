import { useRef, useState, type ClipboardEvent, type KeyboardEvent, type PointerEvent as ReactPointerEvent } from "react";
import { FileText, Paperclip, X } from "lucide-react";
import { useHubs } from "../../connection/HubContext";
import { stageAttachment } from "../../lib/stageAttachment";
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

// An attachment is a path into this machine's filesystem; the client process
// reads it at send time. Picked files, pasted OS-copied files, and staged
// byte-only clips (screenshots) are all the same thing once attached.
interface Attachment {
  path: string;
}

// Returns the text a paste inserted, given the field's value and selection
// before the paste and its value after. Null when nothing was inserted.
function insertedText(
  before: string,
  selStart: number,
  selEnd: number,
  after: string,
): string | null {
  const inserted = after.length - before.length + (selEnd - selStart);
  if (inserted <= 0) return null;
  return after.slice(selStart, selStart + inserted);
}

// Splits a newline-separated list of paths (or file:// URIs, as uri-list
// carries them) into local absolute paths. Returns null when any line is not
// a path, so a paste with unexpected content falls back to the old behavior.
function parsePathList(raw: string): string[] | null {
  const lines = raw
    .split(/\r?\n/)
    .map((line) => line.trim().replace(/^["']|["']$/g, ""))
    .filter((line) => line.length > 0 && !line.startsWith("#"));
  if (lines.length === 0) return null;
  const paths = lines.map((line) => {
    let value = line;
    if (/^file:\/\//i.test(value)) {
      try {
        value = decodeURIComponent(new URL(value).pathname);
      } catch {
        return null;
      }
      // A file URI keeps its leading slash on the drive letter on Windows.
      if (/^\/[A-Za-z]:[\\/]/.test(value)) value = value.slice(1);
    }
    return value.startsWith("/") || /^[A-Za-z]:[\\/]/.test(value) ? value : null;
  });
  return paths.some((path) => path === null) ? null : (paths as string[]);
}

// The file name shown on a chip before (or if) the preview resolves. Display
// only - the client never works out a path from it.
function displayName(path: string): string {
  const segments = path.split(/[\\/]/);
  return segments[segments.length - 1] || path;
}

// One attachment, waiting to be sent: its preview thumbnail (or a file glyph
// for a text file), its name, and a remove button. The preview is built by
// reading the file, the same bytes the send path sends.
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
  const { stream, filesystem } = useHubs();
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
    !isRunning && (text.trim().length > 0 || attachments.length > 0);

  const addAttachments = (entries: Attachment[]) =>
    setAttachments((current) => {
      const seen = new Set(current.map((attachment) => attachment.path));
      return [...current, ...entries.filter((entry) => !seen.has(entry.path))];
    });

  const handleAttach = () => {
    void (async () => {
      const paths = await picker.pickMany({ title: "Attach files" });
      if (paths) addAttachments(paths.map((path) => ({ path })));
    })();
  };

  const removeAttachment = (path: string) =>
    setAttachments((current) => current.filter((attachment) => attachment.path !== path));

  // Stages byte-only clips (e.g. a pasted screenshot) through the client
  // process, which writes them to its temp directory and answers with the
  // staged path. The result enters the attachment list like any picked file.
  const stageFiles = async (files: File[]) => {
    const staged: Attachment[] = [];
    const failures: string[] = [];
    for (const file of files) {
      const result = await stageAttachment(filesystem, file);
      if ("path" in result) {
        staged.push({ path: result.path });
      } else {
        failures.push(`${file.name}: ${result.error}`);
      }
    }
    if (staged.length > 0) addAttachments(staged);
    if (failures.length > 0) setError(failures.join(" "));
  };

  // The clipboard never exposes a file's path to JS: an OS file copy arrives as
  // Files bytes with no text, exactly like a screenshot. The one observable
  // difference is what the browser's default paste does with it - for an OS
  // file copy it inserts the path text (and JS cannot read it first); for
  // bytes like a screenshot it inserts nothing. So the default is never
  // prevented; afterwards the field is compared to its pre-paste value. If the
  // browser inserted text, it is lifted out of the field and attached as a
  // path - the client reads the file at send time, no bytes cross. If nothing
  // was inserted, the clipboard is byte-only data, staged as attachments.
  const handlePaste = (e: ClipboardEvent<HTMLTextAreaElement>) => {
    const files = Array.from(e.clipboardData.files);
    if (files.length === 0) return;
    const field = e.currentTarget;
    const valueBefore = field.value;
    const selStart = field.selectionStart ?? valueBefore.length;
    const selEnd = field.selectionEnd ?? valueBefore.length;
    window.setTimeout(() => {
      const inserted = insertedText(valueBefore, selStart, selEnd, field.value);
      if (inserted !== null) {
        // Without the attachment affordance the path stays in the field as
        // plain text, as it always did.
        if (!canAttach) return;
        const paths = parsePathList(inserted);
        if (paths !== null) {
          setText(valueBefore.slice(0, selStart) + valueBefore.slice(selEnd));
          addAttachments(paths.map((path) => ({ path })));
        }
        // Otherwise the browser inserted some other text (plain text paste); keep it.
        return;
      }
      if (!canAttach) {
        if (files.length > 0) setError("This control cannot attach files.");
        return;
      }
      void stageFiles(files);
    }, 0);
  };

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
            tooltip="Attach files"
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
          onPaste={handlePaste}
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
        title="Attach files"
        mode="file"
        multi
        initialPath={picker.fallbackStartPath}
        onSelect={(path) => picker.resolveFallback(path, false)}
        onSelectMany={picker.resolveFallbackMany}
      />
    </>
  );
}
