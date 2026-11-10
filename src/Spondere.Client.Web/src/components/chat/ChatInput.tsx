import { useState, type KeyboardEvent } from "react";
import { useHubs } from "../../connection/HubContext";
import { Button } from "../ui/Button";
import type { FireControlReport } from "../../types/projections";

interface ChatInputProps {
  streamId: string;
  controlId: string;
  runStatus: string | null;
  // Fired once per accepted send, before the control fires. The chat view
  // uses it to arm a reposition to the new message.
  onSend?: () => void;
}

// Chat input: textarea + send/stop. Send fires the projection input control
// with the typed text; the client process resolves the control to its bound
// trigger node and builds the runtime on demand, so the browser sends no node id
// and needs no start call. Stop is shown while a run is active. Send is disabled
// while a run is in flight, or when the last send reported a failure the author
// has to fix.
export function ChatInput({ streamId, controlId, runStatus, onSend }: ChatInputProps) {
  const { stream } = useHubs();
  const [text, setText] = useState("");
  const [error, setError] = useState<string | null>(null);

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

  // Enter sends; Shift+Enter inserts a newline.
  const handleKeyDown = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === "Enter" && !e.shiftKey) {
      e.preventDefault();
      void handleSend();
    }
  };

  return (
    <div className="chat-input">
      {error !== null && (
        <div className="chat-input-error" role="alert">
          {error}
        </div>
      )}
      <textarea
        className="chat-input-field"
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
    </div>
  );
}
