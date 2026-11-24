// Wire types for the gate hub: the hold request the server pushes when a run
// blocks on a gate decision, and the argument rows it carries. Mirrors the
// server's payload; the browser holds no other gate state.
//
// Enums cross the wire as strings: the hub's JSON protocol registers a string
// enum converter, so holdType arrives as "Supervision" / "BudgetExhaustion".

export const GateHoldType = {
  Supervision: "Supervision",
  BudgetExhaustion: "BudgetExhaustion",
} as const;

export type GateHoldType = (typeof GateHoldType)[keyof typeof GateHoldType];

export type GateDecision = "approve" | "approve_stream" | "deny" | "end_run";

export interface GateHoldArgument {
  label: string;
  value: string;
  isTrigger: boolean;
}

// Usage of the budget channel that tripped a budget-exhaustion hold.
// isTotal true means the total tool-call channel tripped; false means a
// per-tool channel tripped.
export interface GateBudgetHold {
  isTotal: boolean;
  count: number;
  limit: number;
}

export interface GateHold {
  // Correlation id for the resolution; also the key GateHoldResolved carries.
  requestId: string;
  streamId: string;
  holdType: GateHoldType;
  toolDisplayName: string;
  reason: string | null;
  triggerAction: string | null;
  triggerResource: string | null;
  arguments: GateHoldArgument[];
  // Set only on budget-exhaustion holds.
  budget: GateBudgetHold | null;
}
