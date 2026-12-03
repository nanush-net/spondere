import type { CollectionItem, ProjectionChange, ProjectionState } from "../types/projections";
import {
  composeAssistantMessages,
  runIdOf,
  seqOf,
  weaveRunTimelines,
  type RunTimeline,
} from "../domain/timelineModel";

// Derived chat timeline. Built from projection state and patched from the same
// ProjectionStateChanged push. This is not a second state path: it is derived
// from projection state and lives in the TanStack cache.
//
// Full rebuild only on change.isFull (activation, catch-up). Otherwise only the
// runs named by the delta are recomposed - O(changed), not O(all runs).

const CHAT_PROJECTION_ID = "chat";

// The timeline is the chat projection's shape: its slots are what the model
// reads. Another projection's state has no such slots, so it builds no
// timeline rather than an empty one that looks like a stalled conversation.
export function buildTimeline(state: ProjectionState, projectionId: string): RunTimeline[] {
  if (projectionId !== CHAT_PROJECTION_ID) return [];

  return weaveRunTimelines(
    state.collectionSlots["user_messages"] ?? [],
    composeAssistantMessages(
      state.collectionSlots["assistant_messages"] ?? [],
      state.collectionSlots["thinking_traces"] ?? [],
      state.collectionSlots["tool_calls"] ?? [],
    ),
  );
}

export function patchTimeline(
  prev: RunTimeline[] | undefined,
  state: ProjectionState,
  change: ProjectionChange,
  projectionId: string,
): RunTimeline[] {
  if (projectionId !== CHAT_PROJECTION_ID) return [];
  if (!prev) return buildTimeline(state, projectionId);

  const changed = collectChangedByRun(change);
  if (changed.size === 0) return prev;

  const byRun = new Map<string, RunTimeline>();
  for (const timeline of prev) byRun.set(timeline.runId, timeline);

  for (const [runId, delta] of changed) {
    const existing = byRun.get(runId);
    const users = upsertAll(existing?.userMessages ?? [], delta.user, slotSeqIdentity("user_messages"));
    const contents = upsertAll(contentItems(existing), delta.assistant, slotSeqIdentity("assistant_messages"));
    const traces = upsertAll(thinkingItems(existing), delta.thinking, slotSeqIdentity("thinking_traces"));
    const tools = upsertAll(toolItems(existing), delta.tools, slotSeqIdentity("tool_calls"));

    const composed = composeAssistantMessages(contents, traces, tools);
    const rebuilt = weaveRunTimelines(users, composed);
    byRun.set(runId, rebuilt[0] ?? emptyTimeline(runId, users));
  }

  return [...byRun.values()].sort((a, b) => a.seq - b.seq);
}

interface RunDelta {
  user: CollectionItem[];
  assistant: CollectionItem[];
  thinking: CollectionItem[];
  tools: CollectionItem[];
}

// Collect the changed items from a delta, grouped by run and split by slot.
function collectChangedByRun(
  change: ProjectionChange,
): Map<string, RunDelta> {
  const map = new Map<string, RunDelta>();

  for (const collectionChange of change.changedCollectionSlots) {
    for (const item of [
      ...collectionChange.addedItems,
      ...collectionChange.updatedItems,
    ]) {
      const runId = runIdOf(item);
      if (runId === null) continue;

      let delta = map.get(runId);
      if (!delta) {
        delta = { user: [], assistant: [], thinking: [], tools: [] };
        map.set(runId, delta);
      }

      if (collectionChange.slotName === "user_messages") delta.user.push(item);
      else if (collectionChange.slotName === "assistant_messages")
        delta.assistant.push(item);
      else if (collectionChange.slotName === "thinking_traces")
        delta.thinking.push(item);
      else if (collectionChange.slotName === "tool_calls") delta.tools.push(item);
    }
  }

  return map;
}

function contentItems(timeline: RunTimeline | undefined): CollectionItem[] {
  if (!timeline) return [];
  return timeline.assistant.steps
    .filter((step) => step.kind === "content")
    .map((step) => step.item);
}

function thinkingItems(timeline: RunTimeline | undefined): CollectionItem[] {
  if (!timeline) return [];
  return timeline.assistant.steps
    .filter((step) => step.kind === "thinking")
    .map((step) => step.item);
}

function toolItems(timeline: RunTimeline | undefined): CollectionItem[] {
  if (!timeline) return [];
  return timeline.assistant.steps
    .filter((step) => step.kind === "tool_call")
    .map((step) => step.item);
}

// Identity of an item within one collection slot: the slot name plus the
// envelope seq. Seq is unique per item within a slot, and scoping by slot
// keeps cross-slot seq collisions from colliding.
function slotSeqIdentity(slot: string): (item: CollectionItem) => string {
  return (item) => `${slot}|${seqOf(item)}`;
}

// Upsert items by identity: replace a matching item, else append. Mirrors the
// state delta's own add/update semantics. Items key on their slot + seq.
function upsertAll(
  base: CollectionItem[],
  incoming: CollectionItem[],
  identity: (item: CollectionItem) => string,
): CollectionItem[] {
  if (incoming.length === 0) return base;

  const next = [...base];
  for (const item of incoming) {
    const id = identity(item);
    const idx = next.findIndex((x) => identity(x) === id);
    if (idx >= 0) next[idx] = item;
    else next.push(item);
  }
  return next;
}

function emptyTimeline(
  runId: string,
  userMessages: CollectionItem[],
): RunTimeline {
  return {
    runId,
    seq: 0,
    userMessages,
    assistant: { runId, seq: 0, steps: [], usage: null },
  };
}
