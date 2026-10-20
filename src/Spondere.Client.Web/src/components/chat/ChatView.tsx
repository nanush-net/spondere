import { Fragment } from "react";
import { ArrowDown } from "lucide-react";
import { useChatTimeline } from "../../queries/useChatTimeline";
import { useRunStatus } from "../../queries/useRunStatus";
import { MessageBubble } from "./MessageBubble";
import { MessageTitle } from "./MessageTitle";
import { MessageRegion } from "./MessageRegion";
import { ThinkingTrace } from "./ThinkingTrace";
import { ChatInput } from "./ChatInput";
import { IconButton } from "../ui/IconButton";
import { useChatScroll } from "./useChatScroll";
import { timestampOf, seqOf } from "../../domain/timelineModel";
import { cx } from "../../lib/cx";

// The chat projection's input control. The control id is definition data, and
// the browser names the control rather than the node it fires.
const CHAT_CONTROL_ID = 'message-input';

interface ChatViewProps {
  streamId: string;
  projectionId: string;
  instanceRef: string | null;
  assistantName: string;
}

// Chat view: renders the woven run timeline (thinking + content interleaved in
// event order, per run). Reads the derived timeline and run status from the
// TanStack cache - ViewportContent owns the projection subscription.
// TanStack Query is the single source of truth for token data.
//
// Each message is a title (name + time) over a fixed-width message region.
// The assistant's thinking traces live inside its region, above the content.
//
// Scroll behavior is view-layer only (useChatScroll): the last run carries a
// reserved blank area, a user send repositions the new message to half the
// pane, and the view follows the stream only from the bottom.
export function ChatView({ streamId, projectionId, assistantName }: ChatViewProps) {
  const timeline = useChatTimeline(streamId, projectionId);
  const runStatus = useRunStatus(streamId, projectionId);
  const { scrollerRef, following, hasOverflow, onScroll, jumpToBottom, requestYank } =
    useChatScroll(timeline);

  return (
    <div className="chat-view">
      <div className="chat-messages-wrap">
        <div className="chat-messages" ref={scrollerRef} onScroll={onScroll}>
          {timeline.map((run, runIndex) => (
            <Fragment key={run.runId}>
              <div
                className={cx(
                  "chat-run",
                  runIndex === timeline.length - 1 && "chat-run--filling",
                )}
                data-run-id={run.runId}
              >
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
                    <MessageTitle name={assistantName} timestamp={timestampOf(run.assistant.steps[0].item)}/>
                    <MessageRegion>
                      {run.assistant.steps.map((step) =>
                        step.kind === "thinking" ? (
                          <ThinkingTrace key={`thinking-${seqOf(step.item)}`} item={step.item} />
                        ) : (
                          <MessageBubble key={`content-${seqOf(step.item)}`} item={step.item} kind="assistant"/>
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
        {hasOverflow && !following && (
          <IconButton
            icon={ArrowDown}
            tooltip="Scroll to bottom"
            className="chat-scroll-button"
            onClick={jumpToBottom}
          />
        )}
      </div>
      <ChatInput
        streamId={streamId}
        controlId={CHAT_CONTROL_ID}
        runStatus={runStatus}
        onSend={requestYank}
      />
    </div>
  );
}
