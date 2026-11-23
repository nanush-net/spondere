import type { CollectionItem } from "../types/projections";
import { groupBy } from "../lib/groupBy";

// Pure chat-timeline weave. Data in, data out - no React, no state, no I/O.
//
// Two levels:
//   Level 1 (composeAssistantMessages) - one ComposedAssistantMessage per run.
//     The assistant's output for a run is an ordered step loop:
//     thinking -> content -> tool_call -> thinking -> content -> ...
//     Today: one thinking + one content. Loops add steps.
//   Level 2 (weaveRunTimelines) - one RunTimeline per run: the user message(s)
//     that triggered it plus the composed assistant message.
//
// seq ordering: every item carries `seq` (the event envelope seq, written when
// the item is created). On the wire it is a string (server: envelope.Seq?.
// ToString()), so it is parsed here. Missing seq is treated as 0.

export type AssistantStepKind = "thinking" | "content" | "tool_call";

export interface AssistantStep {
  kind: AssistantStepKind;
  item: CollectionItem;
  // The loop iteration the step belongs to, from the item's loop_iteration
  // field. Null outside a loop.
  loopId: string | null;
}

export interface ComposedAssistantMessage {
  runId: string;
  // The first content step's seq - fixed at creation, never re-derived from
  // later content, so the composed message does not move mid-stream.
  seq: number;
  steps: AssistantStep[];
}

export interface RunTimeline {
  runId: string;
  // Min seq across the run's members (user or assistant), so a run with no
  // user message still orders correctly.
  seq: number;
  userMessages: CollectionItem[];
  assistant: ComposedAssistantMessage;
}

// --- item field helpers (shared with the timeline patch layer) ---

export function seqOf(item: CollectionItem): number {
  const raw = item.fields["seq"];
  const n = typeof raw === "number" ? raw : Number(raw);
  return Number.isFinite(n) ? n : 0;
}

export function runIdOf(item: CollectionItem): string | null {
  const raw = item.fields["run_id"];
  return typeof raw === "string" ? raw : null;
}

// ISO-8601 timestamp string from the event envelope (mapped onto items by the
// projection definition). Null when absent.
export function timestampOf(item: CollectionItem): string | null {
  const raw = item.fields["timestamp"];
  return typeof raw === "string" ? raw : null;
}

function loopIdOf(item: CollectionItem): string | null {
  const raw = item.fields["loop_iteration"];
  if (typeof raw === "number" && Number.isFinite(raw)) return String(raw);
  if (typeof raw === "string" && raw !== "") return raw;
  return null;
}

// Level 1 - weave thinking with assistant content and tool calls into one
// composed message per run. Each assistant message anchors a pass; steps attach
// to the latest pass whose anchor is at or before their seq.
export function composeAssistantMessages(
  assistantMessages: CollectionItem[],
  thinkingTraces: CollectionItem[],
  toolCalls: CollectionItem[] = [],
): ComposedAssistantMessage[] {
  const runs = new Map<
    string,
    { contents: CollectionItem[]; traces: CollectionItem[]; tools: CollectionItem[] }
  >();
  const entryFor = (runId: string) => {
    let entry = runs.get(runId);
    if (!entry) {
      entry = { contents: [], traces: [], tools: [] };
      runs.set(runId, entry);
    }
    return entry;
  };

  for (const message of assistantMessages) {
    const runId = runIdOf(message);
    if (runId !== null) entryFor(runId).contents.push(message);
  }
  for (const trace of thinkingTraces) {
    const runId = runIdOf(trace);
    if (runId !== null) entryFor(runId).traces.push(trace);
  }
  for (const call of toolCalls) {
    const runId = runIdOf(call);
    if (runId !== null) entryFor(runId).tools.push(call);
  }

  const composed: ComposedAssistantMessage[] = [];
  for (const [runId, { contents, traces, tools }] of runs) {
    // One pass per assistant message. A pass is identified by the loop
    // iteration of the assistant message that opened it, when the run is inside
    // a loop; otherwise by seq anchoring. A step belongs to the pass with the
    // matching iteration, or, failing that, to the latest pass whose anchor is
    // at or before the step's seq. Steps that precede every anchor collect in
    // a leading bucket.
    const anchors = [...contents]
      .map((content) => ({ anchor: seqOf(content), iteration: loopIdOf(content), content }))
      .sort((a, b) => a.anchor - b.anchor);

    const buckets: { anchor: number; iteration: string | null; contents: CollectionItem[]; traces: CollectionItem[]; tools: CollectionItem[] }[] =
      anchors.map(({ anchor, iteration, content }) => ({ anchor, iteration, contents: [content], traces: [], tools: [] }));

    const attach = (item: CollectionItem): number => {
      const iteration = loopIdOf(item);
      if (iteration !== null) {
        const match = buckets.findIndex((bucket) => bucket.iteration === iteration);
        if (match !== -1) return match;
      }
      const seq = seqOf(item);
      let index = -1;
      for (let i = 0; i < buckets.length; i++) {
        if (buckets[i].anchor <= seq) index = i;
        else break;
      }
      return index;
    };

    // A step that precedes every anchor (no content yet this run) collects in a
    // synthetic leading bucket so it still renders, before the first content.
    let leading: { anchor: number; iteration: string | null; contents: CollectionItem[]; traces: CollectionItem[]; tools: CollectionItem[] } | null = null;
    const bucketFor = (item: CollectionItem) => {
      const index = attach(item);
      if (index === -1) {
        leading ??= { anchor: seqOf(item), iteration: null, contents: [], traces: [], tools: [] };
        return leading;
      }
      return buckets[index];
    };

    for (const trace of traces) bucketFor(trace).traces.push(trace);
    for (const tool of tools) bucketFor(tool).tools.push(tool);
    if (leading) buckets.unshift(leading);

    const steps: AssistantStep[] = [];
    for (const bucket of buckets) {
      const passTraces = [...bucket.traces].sort((a, b) => seqOf(a) - seqOf(b));
      const passContents = [...bucket.contents].sort((a, b) => seqOf(a) - seqOf(b));
      const passTools = [...bucket.tools].sort((a, b) => seqOf(a) - seqOf(b));

      steps.push(
        ...passTraces.map(
          (trace): AssistantStep => ({ kind: "thinking", item: trace, loopId: loopIdOf(trace) }),
        ),
        ...passContents.map(
          (content): AssistantStep => ({ kind: "content", item: content, loopId: loopIdOf(content) }),
        ),
        ...passTools.map(
          (tool): AssistantStep => ({ kind: "tool_call", item: tool, loopId: loopIdOf(tool) }),
        ),
      );
    }

    // Anchor at the first content step's seq (stable); fall back to the min of
    // all steps when a pass has thinking but no content yet.
    const sortedContents = [...contents].sort((a, b) => seqOf(a) - seqOf(b));
    const seq =
      sortedContents.length > 0
        ? seqOf(sortedContents[0])
        : minSeq(steps.map((s) => s.item));

    composed.push({ runId, seq, steps });
  }

  composed.sort((a, b) => a.seq - b.seq);
  return composed;
}

// Level 2 - weave user messages with composed assistant messages into one
// timeline entry per run.
export function weaveRunTimelines(
  userMessages: CollectionItem[],
  composed: ComposedAssistantMessage[],
): RunTimeline[] {
  const usersByRun = groupBy(userMessages, runIdOf);
  const composedByRun = new Map<string, ComposedAssistantMessage>();
  for (const message of composed) composedByRun.set(message.runId, message);

  const runIds = new Set<string>([
    ...usersByRun.keys(),
    ...composedByRun.keys(),
  ]);

  const timelines: RunTimeline[] = [];
  for (const runId of runIds) {
    const users = usersByRun.get(runId) ?? [];
    const assistant = composedByRun.get(runId);

    const seqCandidates = [
      ...users,
      ...(assistant ? assistant.steps.map((s) => s.item) : []),
    ];
    timelines.push({
      runId,
      seq: minSeq(seqCandidates),
      userMessages: users,
      assistant: assistant ?? { runId, seq: 0, steps: [] },
    });
  }

  timelines.sort((a, b) => a.seq - b.seq);
  return timelines;
}

function minSeq(items: CollectionItem[]): number {
  let min = Infinity;
  for (const item of items) {
    const s = seqOf(item);
    if (s < min) min = s;
  }
  return Number.isFinite(min) ? min : 0;
}
