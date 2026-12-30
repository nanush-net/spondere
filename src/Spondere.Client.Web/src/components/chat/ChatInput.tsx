import { useRef, useState, type ClipboardEvent, type KeyboardEvent, type PointerEvent as ReactPointerEvent } from "react";
import { FileText, Paperclip, SendHorizontal, Square, X } from "lucide-react";
import { useHubs } from "../../connection/HubContext";
import type { PathClassification } from "../../types/filesystem";
import { stageAttachment } from "../../lib/stageAttachment";
import { IconButton } from "../ui/IconButton";
import { Tooltip } from "../ui/Tooltip";
import { FileSystemPickerModal } from "../projects/FileSystemPickerModal";
import { useFolderPicker } from "../projects/useFolderPicker";
import { useFilePreview } from "../../queries/useFilePreview";
import { ControlKinds, type FireControlReport } from "../../types/projections";
import type { StreamTotals } from "../../domain/timelineModel";
import { formatStreamTotals } from "../../lib/formatTokens";
import { newPendingSendId, type PendingSend } from "./pendingSend";
import { fileName } from "../../lib/fileName";

interface ChatInputProps {
  streamId: string;
  controlId: string;
  runStatus: string | null;
  // Fired once per accepted send, before the control fires. The chat view
  // uses it to arm a reposition to the new message.
  onSend?: () => void;
  // Fired synchronously when a send is accepted for dispatch, carrying the
  // pending record the chat view renders as an unconfirmed bubble.
  onPendingStart?: (pending: PendingSend) => void;
  // Fired when the fire did not reach the trigger node; the chat view drops
  // the pending bubble and the input restores the draft.
  onPendingFailed?: (id: string) => void;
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

// Parses one pasted line as a path (or file:// URI, as uri-list carries
// them), or returns null when the line is not a path. A line is a path when
// it is an absolute POSIX or Windows path; anything else is treated as text.
function parsePathLine(rawLine: string): string | null {
  const line = rawLine.trim().replace(/^["']|["']$/g, "");
  if (line.length === 0 || line.startsWith("#")) return null;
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
}

// One attachment, waiting to be sent: its preview thumbnail (or a file glyph
// for a text file), its name, and a remove button. The preview is built by
// reading the file, the same bytes the send path sends.
function AttachmentChip({ path, onRemove }: { path: string; onRemove: () => void }) {
  const { data, isError } = useFilePreview(path);
  const preview = data?.preview ?? null;
  const error = isError ? "The file could not be previewed." : (data?.error ?? null);
  const name = preview?.fileName ?? fileName(path);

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
// classified, and stored by the client process, never by the browser. Send and
// Stop are separate buttons side by side: Send stays enabled while a run is
// active and is disabled only when there is nothing to send; Stop is disabled
// when there is no run. The drag handle sizes the textarea the way the pane
// splitters size panes: a 1px hairline with a wide hit area, drag up to grow.
// A null height means the textarea auto-sizes to its content (the default);
// dragging switches to an explicit pixel height, double-clicking the handle
// restores auto sizing.
export function ChatInput({ streamId, controlId, runStatus, onSend, onPendingStart, onPendingFailed, streamTotals, controlKind }: ChatInputProps) {
  const { stream, filesystem } = useHubs();
  const [text, setText] = useState("");
  const [attachments, setAttachments] = useState<Attachment[]>([]);
  // True from the moment a send is accepted for dispatch until the hub call
  // settles. Blocks re-enters while the server is still on the other end.
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [inputHeight, setInputHeight] = useState<number | null>(null);
  const [dragging, setDragging] = useState(false);
  const textareaRef = useRef<HTMLTextAreaElement>(null);
  const dragStart = useRef<{ pointerY: number; height: number } | null>(null);
  const picker = useFolderPicker();

  const canAttach = controlKind === ControlKinds.MultimodalInput;
  const isRunning = runStatus === "Running";
  const canSend = text.trim().length > 0 || attachments.length > 0;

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

  // Asks the client process which pasted paths are files, attaches those as
  // chips, and leaves folder paths in the field as plain text. A path the
  // client cannot classify stays in the field as text as well, and its reason
  // is shown in the error bar. Lines that are not paths at all stay as text.
  const attachPastedPaths = async (
    inserted: string,
    valueBefore: string,
    selStart: number,
    selEnd: number,
  ) => {
    const lines = inserted.split(/\r?\n/);
    const parsed = lines.map(parsePathLine);
    const candidates = parsed.filter((path): path is string => path !== null);
    if (candidates.length === 0) return; // Plain text paste; keep it all.

    let classifications: PathClassification[];
    try {
      classifications = await filesystem.invoke<PathClassification[]>("ClassifyPaths", candidates);
    } catch {
      setError("The pasted paths could not be checked, so they were kept as text.");
      return;
    }

    const kept: string[] = [];
    const attach: string[] = [];
    const errors: string[] = [];
    let index = 0;
    for (let i = 0; i < lines.length; i += 1) {
      const path = parsed[i];
      if (path === null) {
        kept.push(lines[i]);
        continue;
      }
      const classification = classifications[index];
      index += 1;
      if (classification?.kind === "File") {
        attach.push(path);
      } else {
        kept.push(lines[i]);
        if (classification?.kind === "Unknown") {
          errors.push(classification.reason ?? `The path '${path}' could not be checked.`);
        }
      }
    }

    if (attach.length === 0 && errors.length === 0) return; // Only folders: the text stays as pasted.

    setText(valueBefore.slice(0, selStart) + kept.join("\n") + valueBefore.slice(selEnd));
    if (attach.length > 0) addAttachments(attach.map((path) => ({ path })));
    if (errors.length > 0) setError(errors.join(" "));
  };

  // The clipboard never exposes a file's path to JS: an OS file copy arrives as
  // Files bytes with no text, exactly like a screenshot. The one observable
  // difference is what the browser's default paste does with it - for an OS
  // file copy it inserts the path text (and JS cannot read it first); for
  // bytes like a screenshot it inserts nothing. So the default is never
  // prevented; afterwards the field is compared to its pre-paste value. If the
  // browser inserted text, its path lines are lifted out of the field and
  // attached as attachments - folders stay in the field as text - and the
  // client reads the files at send time, no bytes cross. If nothing was
  // inserted, the clipboard is byte-only data, staged as attachments.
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
        void attachPastedPaths(inserted, valueBefore, selStart, selEnd);
        return;
      }
      if (!canAttach) {
        if (files.length > 0) setError("This control cannot attach files.");
        return;
      }
      void stageFiles(files);
    }, 0);
  };

  // Clears the field up front so the send feels instant; the pending bubble
  // stands in for the message until the projection confirms it. If the fire
  // does not reach the trigger node, the pending bubble is dropped and the
  // draft is restored, unless the field already holds new input.
  const handleSend = async () => {
    if (!canSend || sending) return;

    const draftText = text;
    const draftAttachments = attachments;
    const pending: PendingSend = {
      id: newPendingSendId(),
      text: draftText,
      attachments: draftAttachments.map((attachment) => ({ path: attachment.path })),
      startedAt: new Date().toISOString(),
    };

    onSend?.();
    onPendingStart?.(pending);
    setText("");
    setAttachments([]);
    setError(null);
    setSending(true);

    let report: FireControlReport | null = null;
    let invokeError: string | null = null;
    try {
      report = canAttach
        ? await stream.invoke<FireControlReport>(
            "FireCompoundControl",
            streamId,
            controlId,
            draftText,
            draftAttachments.map((attachment) => attachment.path),
          )
        : await stream.invoke<FireControlReport>(
            "FireControl",
            streamId,
            controlId,
            draftText,
          );
    } catch (err) {
      invokeError = err instanceof Error ? err.message : String(err);
    } finally {
      setSending(false);
    }

    // An expected failure is data, not an exception: the control did not reach
    // its trigger node, and the author needs to see why.
    if (report?.status === "Fired") return;

    onPendingFailed?.(pending.id);
    setText((current) => (current === "" ? draftText : current));
    setAttachments((current) => (current.length === 0 ? draftAttachments : current));
    setError(
      invokeError ?? report?.error ?? `The control did not fire (${report?.status ?? "unknown"}).`,
    );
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
        <IconButton
          icon={SendHorizontal}
          tooltip="Send"
          onClick={() => void handleSend()}
          disabled={!canSend || sending}
          tooltipSide="top"
          size={36}
          iconSize={20}
          tone="success"
        />
        <IconButton
          icon={Square}
          tooltip="Stop"
          onClick={() => void handleStop()}
          disabled={!isRunning}
          tooltipSide="top"
          size={36}
          iconSize={14}
          tone="danger"
        />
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
