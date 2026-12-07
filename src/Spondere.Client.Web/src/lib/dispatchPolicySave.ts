import type { DispatchRule } from "../types/entities";

// Hub calls for the dispatch policy writes, kept free of React so the pages and
// the close guard share one path. The hub is the SignalR connection object;
// only the invoke method is used.
interface PolicyHub {
  invoke(method: string, ...args: unknown[]): Promise<unknown>;
}

// Instance save: the write replaces the whole grant set, so every grant in the
// buffer goes out together.
export async function saveInstanceDispatchRules(
  policy: PolicyHub,
  instanceId: string,
  rules: DispatchRule[],
): Promise<void> {
  await policy.invoke("WriteInstanceDispatchPolicy", instanceId, rules);
}
