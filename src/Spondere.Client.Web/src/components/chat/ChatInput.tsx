import { useState, type KeyboardEvent } from "react";
import { useHubs } from "../../connection/HubContext";
import { Button } from "../ui/Button";

interface ChatInputProps {
  streamId: string;
  instanceRef: string | null;
  runStatus: string | null;
  // Fired once per accepted send, before the run is started. The chat view
  // uses it to arm a reposition to the new message.
  onSend?: () => void;
}

// Chat input: textarea + send/stop. Send starts the run for the bound
// instance, then invokes the trigger with the typed text. Stop is shown
// while a run is active. Send is disabled with no instance bound or while
// a run is in flight.
export function ChatInput({ streamId, instanceRef, runStatus, onSend }: ChatInputProps) {
  const { stream } = useHubs();
  const [text, setText] = useState("");

  const isRunning = runStatus === "Running";
  const canSend = instanceRef !== null && !isRunning && text.trim().length > 0;

  const handleSend = async () => {
    if (!canSend || instanceRef === null) return;
    onSend?.();
    await stream.invoke("StartRun", streamId, instanceRef);
    await stream.invoke("InvokeTrigger", streamId, text);
    setText("");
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
      <textarea
        className="chat-input-field"
        value={text}
        placeholder={instanceRef === null ? "No instance bound" : "Message"}
        disabled={instanceRef === null}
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
