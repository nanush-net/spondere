import { Fragment, useCallback, useLayoutEffect, useMemo, useRef, useState } from "react";
import { ArrowDown } from "lucide-react";
import { useChatTimeline } from "../../queries/useChatTimeline";
import { useRunStatus } from "../../queries/useRunStatus";
import { useStreamControls } from "../../queries/useStreamControls";
import { MessageBubble } from "./MessageBubble";
import { MessageTitle } from "./MessageTitle";
import { MessageRegion } from "./MessageRegion";
import { ThinkingTrace } from "./ThinkingTrace";
import { CompactionChip } from "./CompactionChip";
import { NudgeChip } from "./NudgeChip";
import { ToolCallChipGroup } from "./ToolCallChipGroup";
import { ChatInput } from "./ChatInput";
import { PendingMessage } from "./PendingMessage";
import type { PendingSend } from "./pendingSend";
import { IconButton } from "../ui/IconButton";
import { Tooltip } from "../ui/Tooltip";
import { useChatScroll } from "./useChatScroll";
import { timestampOf, seqOf, aggregateStreamTotals, computeInputDeltas, itemUsage, runBlocks, isCompactionItem, isNudgeItem, flattenSteps, type AssistantStep } from "../../domain/timelineModel";
import { formatDelta, formatUsage, formatTurnUsage } from "../../lib/formatTokens";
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

// Group consecutive steps of one iteration (an inference call: its thinking,
// its content, its tool calls - all share loop_iteration). One usage chip is
// rendered per iteration, on the iteration itself, so hovering any part of
// the iteration - thinking, content, or tool calls - reveals the same
// iteration's numbers.
function groupIterations(steps: AssistantStep[]): AssistantStep[][] {
  const iterations: AssistantStep[][] = [];
  for (const step of steps) {
    const key = step.loopId ?? "";
    const last = iterations[iterations.length - 1];
    const lastKey = last === undefined ? undefined : (last[0].loopId ?? "");
    if (last && key === lastKey) {
      last.push(step);
    } else {
      iterations.push([step]);
    }
  }
  return iterations;
}

// The usage chip label for one iteration: the delta against the previous
// usage-reporting call's input. The stream's first call has no delta to
// show, so it renders its full input count instead. Null when the call that
// produced the iteration reported no usage.
function iterationUsageLabel(
  iteration: AssistantStep[],
  inputDeltas: Map<CollectionItem, number | null>,
): string | null {
  const contentStep = iteration.find((s) => s.kind === "content" && !isCompactionItem(s.item) && !isNudgeItem(s.item));
  if (!contentStep) return null;
  const usage = itemUsage(contentStep.item);
  if (!usage) return null;
  const delta = inputDeltas.get(contentStep.item) ?? null;
  return formatUsage(usage, delta === null ? {} : { inputDisplay: formatDelta(delta) });
}

// One consecutive run of assistant steps between user messages. Rendered as an
// assistant message region with its own title, so a user message arriving
// mid-run splits the run into two blocks in event order.
function AssistantStepsBlock({
  steps,
  assistantName,
  inputDeltas,
}: {
  steps: AssistantStep[];
  assistantName: string;
  inputDeltas: Map<CollectionItem, number | null>;
}) {
  return (
    <div className="chat-message chat-message--assistant">
      <MessageTitle name={assistantName} timestamp={timestampOf(steps[0].item)} />
      <MessageRegion>
        {groupIterations(steps).map((iteration) => {
          const usageLabel = iterationUsageLabel(iteration, inputDeltas);
          return (
            <div key={`${seqOf(iteration[0].item)}-${iteration[0].kind}`} className="chat-iteration">
              {groupToolCalls(iteration).map((group) =>
                group.kind === "tool_calls" ? (
                  <ToolCallChipGroup key={`tool-calls-${seqOf(group.items[0])}`} items={group.items} />
                ) : group.step.kind === "thinking" ? (
                  <ThinkingTrace key={`thinking-${seqOf(group.step.item)}`} item={group.step.item} />
                ) : isCompactionItem(group.step.item) ? (
                  <CompactionChip
                    key={`compaction-${seqOf(group.step.item)}`}
                    item={group.step.item}
                    subSteps={group.step.children ?? []}
                  />
                ) : isNudgeItem(group.step.item) ? (
                  <NudgeChip
                    key={`nudge-${seqOf(group.step.item)}`}
                    item={group.step.item}
                  />
                ) : (
                  <MessageBubble key={`content-${seqOf(group.step.item)}`} item={group.step.item} kind="assistant" />
                ),
              )}
              {usageLabel && <span className="chat-message-usage">{usageLabel}</span>}
            </div>
          );
        })}
      </MessageRegion>
    </div>
  );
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
  const { data: controls } = useStreamControls(streamId);
  // The kind the client process resolved for this control's bound trigger;
  // undefined until the metadata lands, which renders the text-only input.
  const controlKind = controls?.find((control) => control.id === CHAT_CONTROL_ID)?.kind;
  const streamTotals = useMemo(
    () => aggregateStreamTotals(timeline.flatMap((run) => flattenSteps(run.assistant.steps))),
    [timeline],
  );
  const inputDeltas = useMemo(() => computeInputDeltas(timeline), [timeline]);

  // Sends that have been fired but whose user messages have not come back
  // through the projection yet. Rendered as pending bubbles below the last
  // run; dropped FIFO as the projection confirms messages.
  const [pendingSends, setPendingSends] = useState<PendingSend[]>([]);
  const userMessageCount = useMemo(
    () => timeline.reduce((count, run) => count + run.userMessages.length, 0),
    [timeline],
  );
  const prevUserMessageCountRef = useRef(userMessageCount);
  useLayoutEffect(() => {
    const diff = userMessageCount - prevUserMessageCountRef.current;
    prevUserMessageCountRef.current = userMessageCount;
    if (diff > 0) {
      setPendingSends((pending) => pending.slice(Math.min(diff, pending.length)));
    }
  }, [userMessageCount]);

  const handlePendingStart = useCallback(
    (pending: PendingSend) => setPendingSends((current) => [...current, pending]),
    [],
  );
  const handlePendingFailed = useCallback(
    (id: string) => setPendingSends((current) => current.filter((pending) => pending.id !== id)),
    [],
  );

  const { scrollerRef, following, hasOverflow, onScroll, jumpToBottom, requestYank } =
    useChatScroll(timeline, pendingSends.length);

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
                {runBlocks(run).map((block) =>
                  block.kind === "user" ? (
                    <div className="chat-message chat-message--user" key={`user-${seqOf(block.item)}`}>
                      <MessageTitle name="You" timestamp={timestampOf(block.item)} />
                      <MessageRegion>
                        <MessageBubble item={block.item} kind="user" />
                      </MessageRegion>
                    </div>
                  ) : (
                    <AssistantStepsBlock
                      key={`assistant-${seqOf(block.steps[0].item)}`}
                      steps={block.steps}
                      assistantName={assistantName}
                      inputDeltas={inputDeltas}
                    />
                  ),
                )}
                {run.assistant.usage && (
                  <Tooltip
                    content="In is the last iteration prompt size. Out is the total output tokens this turn produced. Cache hits is the amount of tokens that used the provider's prefix cache."
                    side="top"
                  >
                    <div className="chat-usage-footer" tabIndex={0}>
                      {formatTurnUsage(run.assistant.usage)}
                    </div>
                  </Tooltip>
                )}
              </div>
              {runIndex < timeline.length - 1 && (
                <hr className="horizontal-chat-line" />
              )}
            </Fragment>
          ))}
          {pendingSends.map((pending) => (
            <PendingMessage key={pending.id} pending={pending} />
          ))}
          <div className="chat-messages-end-spacer" aria-hidden="true" />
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
        onPendingStart={handlePendingStart}
        onPendingFailed={handlePendingFailed}
        streamTotals={streamTotals}
        controlKind={controlKind}
      />
    </div>
  );
}
