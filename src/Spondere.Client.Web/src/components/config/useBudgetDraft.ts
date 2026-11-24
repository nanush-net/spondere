import { useCallback } from "react";
import { useConfigStore } from "../../store/configStore";
import { BUDGET_KEY, parseBudget, serializeBudget, type BudgetChannel, type BudgetValue } from "../../lib/budget";
import type { DraftScope } from "../../lib/scopeKey";

// Reads and writes the budget object living in the config draft. The budget is
// one value under a reserved key, so this hook is the single place that knows
// how to patch a channel (total or one tool) inside it.
export function useBudgetDraft(scope: DraftScope, scopeId: string) {
  const draft = useConfigStore((s) =>
    scope === "instance" ? s.instanceDrafts[scopeId] : s.streamDrafts[scopeId],
  );
  const updateValue = useConfigStore((s) => s.updateValue);

  const raw = draft?.values[BUDGET_KEY];
  const budget: BudgetValue = parseBudget(raw);

  const write = useCallback(
    (next: BudgetValue) => {
      updateValue(scope, scopeId, BUDGET_KEY, serializeBudget(next), "Embedded");
    },
    [scope, scopeId, updateValue],
  );

  const setTotal = useCallback(
    (channel: BudgetChannel | undefined) => {
      const current = parseBudget(raw);
      const next: BudgetValue = { tools: { ...current.tools } };
      if (channel) next.total = channel;
      write(next);
    },
    [raw, write],
  );

  const setTool = useCallback(
    (toolName: string, channel: BudgetChannel | undefined) => {
      const current = parseBudget(raw);
      const tools = { ...current.tools };
      if (channel) tools[toolName] = channel;
      else delete tools[toolName];
      const next: BudgetValue = { tools };
      if (current.total) next.total = current.total;
      write(next);
    },
    [raw, write],
  );

  return { budget, raw, setTotal, setTool };
}
