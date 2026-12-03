import { useRef, useState, type KeyboardEvent, type PointerEvent as ReactPointerEvent } from "react";
import { useHubs } from "../../connection/HubContext";
import { Button } from "../ui/Button";
import { Tooltip } from "../ui/Tooltip";
import type { FireControlReport } from "../../types/projections";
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
}

const MIN_INPUT_HEIGHT = 56;
const MAX_INPUT_VIEWPORT_FRACTION = 0.6;

// Chat input: textarea + send/stop. Send fires the projection input control
// with the typed text; the client process resolves the control to its bound
// trigger node and builds the runtime on demand, so the browser sends no node id
// and needs no start call. Stop is shown while a run is active. Send is disabled
// while a run is in flight, or when the last send reported a failure the author
// has to fix. The drag handle sizes the textarea the way the pane splitters
// size panes: a 1px hairline with a wide hit area, drag up to grow. A null
// height means the textarea auto-sizes to its content (the default);
// dragging switches to an explicit pixel height, double-clicking the handle
// restores auto sizing.
export function ChatInput({ streamId, controlId, runStatus, onSend, streamTotals }: ChatInputProps) {
  const { stream } = useHubs();
  const [text, setText] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [inputHeight, setInputHeight] = useState<number | null>(null);
  const [dragging, setDragging] = useState(false);
  const textareaRef = useRef<HTMLTextAreaElement>(null);
  const dragStart = useRef<{ pointerY: number; height: number } | null>(null);

  const isRunning = runStatus === "Running";
  const canSend = !isRunning && text.trim().length > 0;

  const handleSend = async () => {
    if (!canSend) return;
    onSend?.();

    const result = await stream.invoke<FireControlReport>(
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
    </>
  );
}
