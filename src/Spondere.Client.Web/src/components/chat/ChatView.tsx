import { Fragment } from "react";
import { ArrowDown } from "lucide-react";
import { useChatTimeline } from "../../queries/useChatTimeline";
import { useRunStatus } from "../../queries/useRunStatus";
import { MessageBubble } from "./MessageBubble";
import { MessageTitle } from "./MessageTitle";
import { MessageRegion } from "./MessageRegion";
import { ThinkingTrace } from "./ThinkingTrace";
import { ToolCallChipGroup } from "./ToolCallChipGroup";
import { ChatInput } from "./ChatInput";
import { IconButton } from "../ui/IconButton";
import { useChatScroll } from "./useChatScroll";
import { timestampOf, seqOf, type AssistantStep } from "../../domain/timelineModel";
import type { CollectionItem } from "../../types/projections";
import { cx } from "../../lib/cx";

// The chat projection's input control. The control id is definition data, and
// the browser names the control rather than the node it fires.
const CHAT_CONTROL_ID = 'message-input';

type StepGroup =
  | { kind: "step"; step: AssistantStep }
  | { kind: "tool_calls"; items: CollectionItem[] };

// Collapse runs of consecutive tool_call steps into one group so they render
// as a single chip row; everything else stays a single step.
function groupToolCalls(steps: AssistantStep[]): StepGroup[] {
  const groups: StepGroup[] = [];
  for (const step of steps) {
    if (step.kind === "tool_call") {
      const last = groups[groups.length - 1];
      if (last?.kind === "tool_calls") {
        last.items.push(step.item);
        continue;
      }
      groups.push({ kind: "tool_calls", items: [step.item] });
      continue;
    }
    groups.push({ kind: "step", step });
  }
  return groups;
}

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
// The assistant's steps (thinking traces, content, tool calls) live inside its
// region, in emission order.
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
                      {groupToolCalls(run.assistant.steps).map((group) =>
                        group.kind === "tool_calls" ? (
                          <ToolCallChipGroup key={`tool-calls-${seqOf(group.items[0])}`} items={group.items} />
                        ) : group.step.kind === "thinking" ? (
                          <ThinkingTrace key={`thinking-${seqOf(group.step.item)}`} item={group.step.item} />
                        ) : (
                          <MessageBubble key={`content-${seqOf(group.step.item)}`} item={group.step.item} kind="assistant"/>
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
