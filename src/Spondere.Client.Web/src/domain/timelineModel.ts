import type { CollectionItem } from "../types/projections";
import { readIntField } from "../types/fieldAccess";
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
  // Steps folded into a compaction chip: the pass's thinking traces and tool
  // calls (kind = "compaction"), in seq order. Only set on a chip step.
  children?: AssistantStep[];
}

export interface UsageSummary {
  inputTokens: number;
  outputTokens: number;
  cachedInputTokens: number;
}

// One content step's usage, or null when the event carried no usage data.
export function itemUsage(item: CollectionItem): UsageSummary | null {
  const inputTokens = readIntField(item, "input_tokens");
  const outputTokens = readIntField(item, "output_tokens");
  if (inputTokens === null || outputTokens === null) return null;
  return {
    inputTokens,
    outputTokens,
    cachedInputTokens: readIntField(item, "cached_input_tokens") ?? 0,
  };
}

// Aggregate usage for the footer: the input side is the provider's own
// reading from the latest usage-reporting call (not a sum - the provider
// re-sends the full context each call, so summing would double-count it);
// output tokens sum across calls because each call generates new tokens.
// The cached-input count comes from that same latest call. Null when no
// step reported usage.
function aggregateUsage(steps: AssistantStep[]): UsageSummary | null {
  let outputTokens = 0;
  let latest: UsageSummary | null = null;
  for (const step of steps) {
    if (step.kind !== "content") continue;
    const usage = itemUsage(step.item);
    if (!usage) continue;
    outputTokens += usage.outputTokens;
    latest = usage;
  }
  return latest ? { ...latest, outputTokens } : null;
}

// Stream-wide totals for the input box footer. Context window is the live
// size of the conversation: the latest call's input plus its output. In is
// every input token sent, minus those served from cache (the arithmetic
// meaning of "total non-cached input"). Out is every output token generated.
export interface StreamTotals {
  contextWindow: number;
  totalIn: number;
  totalOut: number;
  totalCacheHits: number;
}

// Aggregates the content steps' usage into the stream footer's figures.
// Null when no call reported usage.
export function aggregateStreamTotals(steps: AssistantStep[]): StreamTotals | null {
  let totalIn = 0;
  let totalOut = 0;
  let totalCacheHits = 0;
  let lastIn = 0;
  let lastOut = 0;
  let any = false;
  for (const step of steps) {
    if (step.kind !== "content") continue;
    const usage = itemUsage(step.item);
    if (!usage) continue;
    any = true;
    totalIn += usage.inputTokens;
    totalOut += usage.outputTokens;
    totalCacheHits += usage.cachedInputTokens;
    lastIn = usage.inputTokens;
    lastOut = usage.outputTokens;
  }
  if (!any) return null;
  return {
    contextWindow: lastIn + lastOut,
    totalIn: totalIn - totalCacheHits,
    totalOut,
    totalCacheHits,
  };
}

export interface ComposedAssistantMessage {
  runId: string;
  // The first content step's seq - fixed at creation, never re-derived from
  // later content, so the composed message does not move mid-stream.
  seq: number;
  steps: AssistantStep[];
  // Footer usage: the latest usage-reporting call's input/cached figures (the
  // provider's own count, not a sum) with output summed across the run. Null
  // when no step reported usage - the UI shows nothing rather than zeros.
  usage: UsageSummary | null;
}

export interface RunTimeline {
  runId: string;
  // Min seq across the run's members (user or assistant), so a run with no
  // user message still orders correctly.
  seq: number;
  userMessages: CollectionItem[];
  assistant: ComposedAssistantMessage;
}

// Every step, folded children included. The fold nests compaction-tagged
// thinking/tool steps under their chip; anything that re-derives item lists
// from the steps must see through the fold.
export function flattenSteps(steps: AssistantStep[]): AssistantStep[] {
  return steps.flatMap((step) =>
    step.children && step.children.length > 0 ? [step, ...step.children] : [step],
  );
}

// One ordered block within a run's body: a user message, or a run of
// assistant steps between two user messages. A message that enters a run
// mid-flight (an agent reply re-entering the manager's run) renders where it
// happened, not above the run's assistant output.
export type RunBlock =
  | { kind: "user"; item: CollectionItem }
  | { kind: "assistant"; steps: AssistantStep[] };

// Interleaves a run's user messages with its assistant steps. The steps keep
// the order composeAssistantMessages produced (thinking, content, tool calls
// per iteration): item seqs are not an order within an iteration (a content
// item carries its InferenceStarted seq, a thinking item carries its first
// chunk's seq, and a rebuilt thinking item may carry none). A user message
// splices in before the first step whose known seq exceeds its own; steps
// without a seq never trigger a splice early.
export function runBlocks(run: RunTimeline): RunBlock[] {
  const stepSeq = (step: AssistantStep): number => {
    const raw = step.item.fields["seq"];
    const parsed = typeof raw === "number" ? raw : Number(raw);
    return raw === undefined || raw === null || raw === "" || !Number.isFinite(parsed)
      ? Number.POSITIVE_INFINITY
      : parsed;
  };

  const users = [...run.userMessages].sort((a, b) => seqOf(a) - seqOf(b));

  const blocks: RunBlock[] = [];
  let assistant: AssistantStep[] = [];
  const flushAssistant = () => {
    if (assistant.length > 0) {
      blocks.push({ kind: "assistant", steps: assistant });
      assistant = [];
    }
  };

  let ui = 0;
  for (const step of run.assistant.steps) {
    const threshold = stepSeq(step);
    while (ui < users.length && seqOf(users[ui]) <= threshold) {
      flushAssistant();
      blocks.push({ kind: "user", item: users[ui] });
      ui += 1;
    }
    assistant.push(step);
  }
  while (ui < users.length) {
    flushAssistant();
    blocks.push({ kind: "user", item: users[ui] });
    ui += 1;
  }
  flushAssistant();
  return blocks;
}

// --- item field helpers (shared with the timeline patch layer) ---

// A compaction-pass item: any item the projection derived from a "compaction"-tagged
// event - the assistant-message item that opens the pass (the chip), and the
// thinking traces and tool calls folded into it. Rendered as chip content,
// never as standalone steps.
export function isCompactionItem(item: CollectionItem): boolean {
  return item.fields["kind"] === "compaction";
}

// A nudge item is an assistant-message item the projection derived from a
// "nudge"-tagged instruction event. The renderer shows the item as a chip,
// never as a standalone message bubble.
export function isNudgeItem(item: CollectionItem): boolean {
  return item.fields["kind"] === "nudge";
}

// Fold the compaction-tagged steps into the chip steps: every compaction-kind
// thinking/tool_call step attaches to the latest chip at or before its seq, or
// to the first chip when none qualifies. The chip step keeps its position.
// Steps pass through untouched when the run holds no chip.
export function foldCompactionSteps(steps: AssistantStep[]): AssistantStep[] {
  const isChip = (step: AssistantStep) =>
    step.kind === "content" && isCompactionItem(step.item);
  const isChild = (step: AssistantStep) => !isChip(step) && isCompactionItem(step.item);

  const chips = steps.filter(isChip);
  if (chips.length === 0) return steps;

  const children = new Map<AssistantStep, AssistantStep[]>();
  for (const chip of chips) children.set(chip, []);

  for (const step of steps) {
    if (!isChild(step)) continue;
    // The pass's thinking emits before its content, so a child may precede
    // every chip in emission order; bucket order is seq order, so walk the
    // chips in order and keep the last one at or before this step's seq.
    let target = chips[0];
    for (const chip of chips) {
      if (seqOf(chip.item) <= seqOf(step.item)) target = chip;
      else break;
    }
    children.get(target)!.push(step);
  }

  const merged = new Map<AssistantStep, AssistantStep>(
    chips.map((chip) => [
      chip,
      {
        ...chip,
        children: (children.get(chip) ?? []).slice().sort((a, b) => seqOf(a.item) - seqOf(b.item)),
      },
    ]),
  );

  return steps
    .filter((step) => !isChild(step))
    .map((step) => merged.get(step) ?? step);
}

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

    const folded = foldCompactionSteps(steps);

    // Anchor at the first content step's seq (stable); fall back to the min of
    // all steps when a pass has thinking but no content yet.
    const sortedContents = [...contents].sort((a, b) => seqOf(a) - seqOf(b));
    const seq =
      sortedContents.length > 0
        ? seqOf(sortedContents[0])
        : minSeq(folded.map((s) => s.item));

    composed.push({ runId, seq, steps: folded, usage: aggregateUsage(folded) });
  }

  composed.sort((a, b) => a.seq - b.seq);
  return composed;
}

// Per-step delta of input tokens against the previous usage-reporting call
// in the stream, keyed by item identity. The first usage-reporting call maps
// to null, meaning "show the full count"; calls without usage get no entry.
// Computed over the whole timeline so tool-loop iterations and later runs
// delta against whatever ran before them, not against their own run.
export function computeInputDeltas(timelines: RunTimeline[]): Map<CollectionItem, number | null> {
  const deltas = new Map<CollectionItem, number | null>();
  let previousInput: number | null = null;
  for (const timeline of timelines) {
    for (const step of flattenSteps(timeline.assistant.steps)) {
      if (step.kind !== "content") continue;
      const input = readIntField(step.item, "input_tokens");
      if (input === null) continue;
      deltas.set(step.item, previousInput === null ? null : input - previousInput);
      previousInput = input;
    }
  }
  return deltas;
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
      assistant: assistant ?? { runId, seq: 0, steps: [], usage: null },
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
