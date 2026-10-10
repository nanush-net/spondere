import { Fragment } from "react";
import { useChatTimeline } from "../../queries/useChatTimeline";
import { useRunStatus } from "../../queries/useRunStatus";
import { MessageBubble } from "./MessageBubble";
import { MessageTitle } from "./MessageTitle";
import { MessageRegion } from "./MessageRegion";
import { ThinkingTrace } from "./ThinkingTrace";
import { ChatInput } from "./ChatInput";
import { timestampOf, seqOf } from "../../domain/timelineModel";

interface ChatViewProps {
  streamId: string;
  instanceRef: string | null;
  assistantName: string;
}

// Chat view: renders the woven run timeline (thinking + content interleaved in
// event order, per run). Reads the derived timeline and run status from the
// TanStack cache - ViewportContent owns the projection subscription (D-UI-045).
// TanStack Query is the single source of truth for token data - D-UI-049.
//
// Each message is a title (name + time) over a fixed-width message region.
// The assistant's thinking traces live inside its region, above the content.
export function ChatView({ streamId, instanceRef, assistantName }: ChatViewProps) {
  const timeline = useChatTimeline(streamId);
  const runStatus = useRunStatus(streamId);

  return (
    <div className="chat-view">
      <div className="chat-messages">
        {timeline.map((run, runIndex) => (
          <Fragment key={run.runId}>
            <div className="chat-run">
              {run.userMessages.map((item) => (
                <div className="chat-message chat-message--user" key={`user-${seqOf(item)}`}>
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
                    {run.assistant.steps.map((step) =>
                      step.kind === "thinking" ? (
                        <ThinkingTrace key={`thinking-${seqOf(step.item)}`} item={step.item} />
                      ) : (
                        <MessageBubble
                          key={`content-${seqOf(step.item)}`}
                          item={step.item}
                          kind="assistant"
                        />
                      ),
                    )}
                  </MessageRegion>
                </div>
              )}
            </div>
            {runIndex < timeline.length - 1 && (
              <hr className="horizontal-chat-line" />
            )}
          </Fragment>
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
