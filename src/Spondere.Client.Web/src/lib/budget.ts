// The budget value carried by the config chain ("budget" key in the profile /
// stream override). Shape: { total?: channel, tools: { name: channel } } where
// a channel is { limit, rule }. An absent total means no cap on the shared
// channel; a tool with no entry draws from the total. An empty object means
// no budget at all. Parsing is forgiving: junk channels are dropped so a
// hand-edited profile never crashes the editor.

// The reserved profile key the budget rides. Not a graph input; the validator
// exempts it and the resolver reads it from the effective profile.
export const BUDGET_KEY = "budget";

export type BudgetRule = "Deny" | "Hitl" | "EndRun";

export interface BudgetChannel {
  limit: number;
  rule: BudgetRule;
}

export interface BudgetValue {
  total?: BudgetChannel;
  tools: Record<string, BudgetChannel>;
}

export const BUDGET_RULES: { value: BudgetRule; word: string }[] = [
  { value: "Deny", word: "Deny" },
  { value: "Hitl", word: "HITL" },
  { value: "EndRun", word: "End run" },
];

const RULE_LOOKUP: Record<string, BudgetRule> = {
  deny: "Deny",
  hitl: "Hitl",
  endrun: "EndRun",
};

function parseChannel(value: unknown): BudgetChannel | undefined {
  if (typeof value !== "object" || value === null) return undefined;
  const record = value as Record<string, unknown>;

  const limit = typeof record.limit === "number" ? record.limit : Number.NaN;
  if (!Number.isInteger(limit) || limit < 1) return undefined;

  const ruleRaw = typeof record.rule === "string" ? record.rule.toLowerCase() : "";
  const rule = RULE_LOOKUP[ruleRaw];
  if (!rule) return undefined;

  return { limit, rule };
}

// Parse an unknown stored value into a BudgetValue. Never throws; malformed
// channels are dropped. Anything unusable yields an empty budget.
export function parseBudget(value: unknown): BudgetValue {
  if (typeof value !== "object" || value === null) return { tools: {} };
  const record = value as Record<string, unknown>;

  const total = parseChannel(record.total);

  const tools: Record<string, BudgetChannel> = {};
  const rawTools = record.tools;
  if (typeof rawTools === "object" && rawTools !== null) {
    for (const [name, raw] of Object.entries(rawTools as Record<string, unknown>)) {
      const channel = parseChannel(raw);
      if (channel) tools[name] = channel;
    }
  }

  return total ? { total, tools } : { tools };
}

// Serialize back to the stored shape. An empty budget serializes as
// { tools: {} }, which the resolver reads as "no budget" - never null, so the
// key stays a plain object end to end.
export function serializeBudget(budget: BudgetValue): Record<string, unknown> {
  // The wire form is the lowercased rule name ("EndRun" -> "endrun"); the
  // server parses case-insensitively and stores the lowercase form.
  const wire = (channel: BudgetChannel): Record<string, unknown> => ({
    limit: channel.limit,
    rule: channel.rule.toLowerCase(),
  });
  const out: Record<string, unknown> = {
    tools: Object.fromEntries(Object.entries(budget.tools).map(([name, channel]) => [name, wire(channel)])),
  };
  if (budget.total) out.total = wire(budget.total);
  return out;
}

// Channel equality, tolerant of undefined (both absent = equal).
export function channelEquals(a: BudgetChannel | undefined, b: BudgetChannel | undefined): boolean {
  if (!a || !b) return a === b;
  return a.limit === b.limit && a.rule === b.rule;
}
