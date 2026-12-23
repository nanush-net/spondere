import { useEffect, useState } from "react";
import { Tooltip } from "../ui/Tooltip";
import { BUDGET_RULES, type BudgetChannel, type BudgetRule } from "../../lib/budget";

interface BudgetControlsProps {
  idPrefix: string;
  // "total" and "tool" only change the tooltip wording.
  kind: "total" | "tool";
  channel: BudgetChannel | undefined;
  onChange: (channel: BudgetChannel | undefined) => void;
  // Locked rows render the same controls disabled; the values stay visible.
  disabled?: boolean;
}

// The three budget controls shared by the total row and each tool card: the
// Set Budget checkbox, the Budget limit, and the Limit Rule select, laid out
// in one line. The limit and the rule stay muted until the checkbox is on; an
// unchecked channel is absent from the stored budget.
export function BudgetControls({ idPrefix, kind, channel, onChange, disabled }: BudgetControlsProps) {
  const enabled = channel !== undefined;
  const scope = kind === "total" ? "total" : "this tool";

  const toggle = (checked: boolean) => {
    onChange(checked ? { limit: 10, rule: "Deny" } : undefined);
  };

  return (
    <div className="budget-controls">
      <label className="budget-item" htmlFor={`${idPrefix}-enabled`}>
        <Tooltip
          content={
            kind === "total"
              ? "Cap total tool calls per run across every tool that has no budget of its own."
              : "Give this tool its own budget. When off, the tool draws from the total budget."
          }
        >
          <span className="budget-label">Set Budget</span>
        </Tooltip>
        <input
          id={`${idPrefix}-enabled`}
          type="checkbox"
          className="budget-checkbox"
          checked={enabled}
          disabled={disabled}
          onChange={(event) => toggle(event.target.checked)}
        />
      </label>

      <label className="budget-item" htmlFor={`${idPrefix}-limit`}>
        <Tooltip content={`Maximum calls per run before the limit rule fires, counted for ${scope}.`}>
          <span className="budget-label">Budget</span>
        </Tooltip>
        <BudgetLimitInput
          id={`${idPrefix}-limit`}
          value={channel?.limit}
          disabled={disabled || !enabled}
          onCommit={(limit) => channel && onChange({ ...channel, limit })}
        />
      </label>

      <label className="budget-item" htmlFor={`${idPrefix}-rule`}>
        <Tooltip content="What happens when the budget runs out: Deny blocks the call, HITL asks first, End run stops the run.">
          <span className="budget-label">Limit Rule</span>
        </Tooltip>
        <select
          id={`${idPrefix}-rule`}
          className="fs-access-select budget-rule-select"
          disabled={disabled || !enabled}
          value={channel?.rule ?? "Deny"}
          onChange={(event) => channel && onChange({ ...channel, rule: event.target.value as BudgetRule })}
        >
          {BUDGET_RULES.map((rule) => (
            <option key={rule.value} value={rule.value}>
              {rule.word}
            </option>
          ))}
        </select>
      </label>
    </div>
  );
}

// The limit field keeps a local string so typing is not fighting the stored
// number; it commits only valid integers and re-syncs when the stored value
// changes underneath it.
function BudgetLimitInput({
  id,
  value,
  disabled,
  onCommit,
}: {
  id: string;
  value: number | undefined;
  disabled: boolean;
  onCommit: (limit: number) => void;
}) {
  const [text, setText] = useState(value !== undefined ? String(value) : "");

  useEffect(() => {
    setText(value !== undefined ? String(value) : "");
  }, [value]);

  return (
    <input
      id={id}
      type="number"
      min={1}
      step={1}
      className="budget-number"
      disabled={disabled}
      value={text}
      onChange={(event) => {
        setText(event.target.value);
        const parsed = Number(event.target.value);
        if (Number.isInteger(parsed) && parsed >= 1) onCommit(parsed);
      }}
    />
  );
}
