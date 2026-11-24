import type { ToolPolicyRuleType } from "../types/entities";
import type { ToolDraft } from "../store/configStore";
import { changedStreamOverrides, fullToolRules } from "./configUtils";

// Hub calls for the tool policy writes, kept free of React so the pages and the
// close guard share one path. The hub is the SignalR connection object; only the
// invoke method is used.
interface PolicyHub {
  invoke(method: string, ...args: unknown[]): Promise<unknown>;
}

// Instance save: the write replaces the whole rule set, so every tool in the
// buffer goes out together.
export async function saveInstanceToolRules(
  policy: PolicyHub,
  instanceId: string,
  draft: ToolDraft,
): Promise<void> {
  await policy.invoke("WriteInstanceToolRules", instanceId, fullToolRules(draft));
}

// Stream save: one override per changed tool. Picking the instance base value
// clears the override; anything else narrows to the picked rule.
export async function saveStreamToolOverrides(
  policy: PolicyHub,
  streamId: string,
  draft: ToolDraft,
  instanceBase: Record<string, ToolPolicyRuleType>,
): Promise<void> {
  const changed = changedStreamOverrides(draft, instanceBase);
  await Promise.all(
    changed.map(({ toolName, restriction }) =>
      policy.invoke("WriteStreamToolPolicyOverride", streamId, toolName, restriction),
    ),
  );
}
