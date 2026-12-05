import { useRef, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { Modal, type ModalButton } from "../ui/Modal";
import { useHubs } from "../../connection/HubContext";
import { useStreamHold, clearGateHold } from "../../queries/useStreamHold";
import { GateHoldType, type GateDecision } from "../../types/gate";

// The hold modal for one stream. Mounted by the stream viewport, so a hold is
// only answerable from the stream it belongs to. The gate queues holds within
// a stream, so at most one is shown; a hold for a stream whose viewport is
// not open surfaces through the status pill instead.
//
// The modal is contained in its viewport (scope="viewport"): the hold blocks
// this stream's viewport and nothing else. The rest of the UI stays usable
// while it waits, and the same window can answer a hold on another stream.
//
// The server push is the source of truth: the modal renders whatever the
// hold cache holds for this stream and disappears when the hold is cleared
// (resolved here, in another tab, or by a GateHoldResolved push).
export function GateHoldModal({ streamId }: { streamId: string }) {
  const { gate } = useHubs();
  const queryClient = useQueryClient();
  const hold = useStreamHold(streamId);

  const [grant, setGrant] = useState("");
  const [message, setMessage] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  // A ref mirrors the busy flag so a second click in the same tick cannot
  // slip a second resolution past the state update.
  const submittingRef = useRef(false);

  // Reset the draft whenever a different hold arrives, so a stale grant or
  // note from a resolved hold never leaks into the next one.
  const holdKey = hold?.requestId ?? null;
  const [seenHold, setSeenHold] = useState(holdKey);
  if (holdKey !== seenHold) {
    setSeenHold(holdKey);
    setGrant("");
    setMessage("");
    setError(null);
    setSubmitting(false);
    submittingRef.current = false;
  }

  if (!hold) return null;

  const isBudgetHold = hold.holdType === GateHoldType.BudgetExhaustion;

  const resolve = async (decision: GateDecision, needsGrant: boolean) => {
    let grantValue: number | null = null;
    if (needsGrant) {
      const parsed = Number(grant);
      if (!Number.isFinite(parsed) || !Number.isInteger(parsed) || parsed < 1) {
        setError("Enter a whole number of units, 1 or more.");
        return;
      }
      grantValue = parsed;
    }

    if (submittingRef.current) return;
    submittingRef.current = true;
    setSubmitting(true);
    setError(null);
    try {
      const accepted = await gate.invoke<boolean>(
        "ResolveGate",
        hold.requestId,
        decision,
        grantValue,
        message.trim() === "" ? null : message.trim(),
      );
      if (accepted) {
        // Optimistic clear; the GateHoldResolved push converges every tab on
        // the same state.
        clearGateHold(queryClient, hold.requestId);
        return;
      }
      setError("The gate did not accept this resolution. It may have already been resolved.");
    } catch {
      setError("Could not reach the gate. The hold is still open - try again.");
    } finally {
      submittingRef.current = false;
      setSubmitting(false);
    }
  };

  const buttons: ModalButton[] = [];
  if (isBudgetHold) {
    buttons.push({
      label: "Grant and approve",
      tone: "primary",
      onClick: () => void resolve("approve", true),
    });
  } else {
    buttons.push({ label: "Approve", tone: "primary", onClick: () => void resolve("approve", false) });
  }
  buttons.push({ label: "Deny", tone: "danger", onClick: () => void resolve("deny", false) });
  buttons.push({ label: "End run", onClick: () => void resolve("end_run", false) });

  return (
    <Modal
      open
      onClose={() => undefined}
      title={isBudgetHold ? "Budget Exhausted" : "Approval required"}
      titleClassName="gate-hold__title"
      buttons={buttons}
      wide
      scope="viewport"
    >
      <div className="gate-hold">
        {isBudgetHold && hold.budget ? (
          <div className="gate-hold__budget">
            <p className="modal-message gate-hold__budget-question">
              {hold.budget.isTotal ? (
                "The total tool call budget has been exhausted. Would you like to grant additional budget?"
              ) : (
                <>
                  The tool <strong>{hold.toolDisplayName}</strong> budget has been exhausted. Would you like to grant
                  additional budget?
                </>
              )}
            </p>
            <p className="gate-hold__budget-usage">
              {hold.budget.count} of {hold.budget.limit} calls used
            </p>
          </div>
        ) : (
          <p className="modal-message gate-hold__tool">
            {hold.toolDisplayName}
            {hold.triggerAction ? ` - ${hold.triggerAction}` : ""}
            {hold.triggerResource ? ` (${hold.triggerResource})` : ""}
          </p>
        )}

        {hold.arguments.length > 0 && (
          <div className="gate-hold__args">
            {hold.arguments.map((argument, index) => (
              <div
                key={`${argument.label}-${index}`}
                className={argument.isTrigger ? "gate-hold__arg gate-hold__arg--trigger" : "gate-hold__arg"}
              >
                <span className="gate-hold__arg-label">{argument.label}:</span>
                <span className="gate-hold__arg-value">{argument.value}</span>
              </div>
            ))}
          </div>
        )}

        <hr className="gate-hold__divider" />

        {isBudgetHold && (
          <label className="gate-hold__field">
            <span className="gate-hold__field-label">Grant units</span>
            <input
              className="text-input text-input--single gate-hold__grant"
              type="number"
              min={1}
              step={1}
              value={grant}
              autoFocus
              onChange={(event) => setGrant(event.target.value)}
            />
          </label>
        )}

        <label className="gate-hold__field">
          <span className="gate-hold__field-label">Note (optional)</span>
          <input
            className="text-input text-input--single"
            type="text"
            value={message}
            onChange={(event) => setMessage(event.target.value)}
          />
        </label>

        {error && <p className="gate-hold__error">{error}</p>}
        {submitting && <p className="gate-hold__pending">Sending…</p>}
      </div>
    </Modal>
  );
}
