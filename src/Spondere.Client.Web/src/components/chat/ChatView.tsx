import { useProjectionState } from "../../queries/useProjectionState";
import { useChatTimeline } from "../../queries/useChatTimeline";
import { MessageBubble } from "./MessageBubble";
import { MessageTitle } from "./MessageTitle";
import { MessageRegion } from "./MessageRegion";
import { ThinkingTrace } from "./ThinkingTrace";
import { ChatInput } from "./ChatInput";
import { timestampOf } from "./weave";

interface ChatViewProps {
  streamId: string;
  instanceRef: string | null;
  assistantName: string;
}

// Chat view: renders the woven run timeline (thinking + content interleaved in
// event order, per run). Reads projection state for run status and the derived
// timeline for messages. TanStack Query is the single source of truth for token
// data - D-UI-049.
//
// Each message is a title (name + time) over a fixed-width message region.
// The assistant's thinking traces live inside its region, above the content.
export function ChatView({ streamId, instanceRef, assistantName }: ChatViewProps) {
  const { data: state } = useProjectionState(streamId);
  const timeline = useChatTimeline(streamId);

  if (!state) {
    return (
      <div className="chat-view chat-view--loading">
        <span className="chat-loading">Loading projection...</span>
      </div>
    );
  }

  const runStatus = (state.valueSlots["run_status"] as string | null) ?? null;

  return (
    <div className="chat-view">
      <div className="chat-status-row">
        <span
          className={`chat-status-badge chat-status-badge--${(
            runStatus ?? "idle"
          ).toLowerCase()}`}
        >
          {runStatus ?? "Idle"}
        </span>
      </div>
      <div className="chat-messages">
        {timeline.map((run) => (
          <div className="chat-run" key={run.runId}>
            {run.userMessages.map((item, index) => (
              <div className="chat-message chat-message--user" key={`user-${index}`}>
                <MessageTitle name="You" timestamp={timestampOf(item)} />
                <MessageRegion>
                  <MessageBubble item={item} kind="user" />
                </MessageRegion>
              </div>
            ))}

            {run.assistant.steps.length > 0 && (
              <div className="chat-message chat-message--assistant">
                <MessageTitle
                  name={assistantName}
                  timestamp={timestampOf(run.assistant.steps[0].item)}
                />
                <MessageRegion>
                  {run.assistant.steps.map((step, index) =>
                    step.kind === "thinking" ? (
                      <ThinkingTrace key={`thinking-${index}`} item={step.item} />
                    ) : (
                      <MessageBubble
                        key={`content-${index}`}
                        item={step.item}
                        kind="assistant"
                      />
                    ),
                  )}
                </MessageRegion>
              </div>
            )}
          </div>
        ))}
      </div>
      <ChatInput
        streamId={streamId}
        instanceRef={instanceRef}
        runStatus={runStatus}
      />
    </div>
  );
}
