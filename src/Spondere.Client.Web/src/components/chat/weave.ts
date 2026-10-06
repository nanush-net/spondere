import type { CollectionItem } from "../../types/wire";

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
  // Reserved: loop iteration id (D-ES-020). Null until loop_context is mapped
  // onto projection items.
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

// Identity of one item within a slot: node_id + run_id + loop_id. Unique per
// inference pass today (one pass per node per run); loop_id keeps passes
// distinct once loop_context is mapped onto items. Null when the item lacks
// node_id or run_id.
export function itemIdentity(item: CollectionItem): string | null {
  const nodeId = item.fields["node_id"];
  const runId = runIdOf(item);
  if (typeof nodeId !== "string" || runId === null) return null;
  const loopId = item.fields["loop_id"];
  return `${nodeId}|${runId}|${typeof loopId === "string" ? loopId : ""}`;
}

function loopIdOf(item: CollectionItem): string | null {
  const raw = item.fields["loop_id"];
  return typeof raw === "string" ? raw : null;
}

// Level 1 - weave thinking with assistant content into one composed message per
// run. Thinking traces attach to their pass (node_id + run_id + loop_id); the
// merged steps are ordered by seq.
export function composeAssistantMessages(
  assistantMessages: CollectionItem[],
  thinkingTraces: CollectionItem[],
): ComposedAssistantMessage[] {
  const runs = new Map<string, { contents: CollectionItem[]; traces: CollectionItem[] }>();
  const entryFor = (runId: string) => {
    let entry = runs.get(runId);
    if (!entry) {
      entry = { contents: [], traces: [] };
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

  const composed: ComposedAssistantMessage[] = [];
  for (const [runId, { contents, traces }] of runs) {
    const contentsByPass = groupBy(contents, itemIdentity);
    const tracesByPass = groupBy(traces, itemIdentity);
    const passKeys = new Set<string>([
      ...contentsByPass.keys(),
      ...tracesByPass.keys(),
    ]);

    // One entry per inference pass. Within a pass the order is thinking then
    // content - NOT seq order: InferenceStarted (which creates the content
    // item) is emitted before ThinkingStarted (first reasoning token), so a
    // seq sort would put content above thinking. Passes are ordered by when
    // they started (min seq of their items), so a loop reads
    // thinking -> content -> (tool call) -> thinking -> content.
    const passes: { seq: number; steps: AssistantStep[] }[] = [];
    for (const key of passKeys) {
      const passTraces = [...(tracesByPass.get(key) ?? [])].sort(
        (a, b) => seqOf(a) - seqOf(b),
      );
      const passContents = [...(contentsByPass.get(key) ?? [])].sort(
        (a, b) => seqOf(a) - seqOf(b),
      );

      const steps: AssistantStep[] = [
        ...passTraces.map(
          (trace): AssistantStep => ({
            kind: "thinking",
            item: trace,
            loopId: loopIdOf(trace),
          }),
        ),
        ...passContents.map(
          (content): AssistantStep => ({
            kind: "content",
            item: content,
            loopId: loopIdOf(content),
          }),
        ),
      ];

      passes.push({ seq: minSeq([...passTraces, ...passContents]), steps });
    }
    passes.sort((a, b) => a.seq - b.seq);
    const steps = passes.flatMap((pass) => pass.steps);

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

function groupBy(
  items: CollectionItem[],
  keyOf: (item: CollectionItem) => string | null,
): Map<string, CollectionItem[]> {
  const map = new Map<string, CollectionItem[]>();
  for (const item of items) {
    const key = keyOf(item);
    if (key === null) continue;
    const list = map.get(key);
    if (list) list.push(item);
    else map.set(key, [item]);
  }
  return map;
}

function minSeq(items: CollectionItem[]): number {
  let min = Infinity;
  for (const item of items) {
    const s = seqOf(item);
    if (s < min) min = s;
  }
  return Number.isFinite(min) ? min : 0;
}
