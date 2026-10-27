import { Tooltip } from "../ui/Tooltip";

// The surfacing checkbox's explanation, shown on hover beside its label.
export const SURFACE_HINT = "Surface input to instance config profile";

interface SurfaceToggleProps {
  checked: boolean;
  onChange: (checked: boolean) => void;
}

// The author's surfacing choice for one input, port or value field alike.
//
// One control for both because the choice is the same one: an embedded value is in
// the instance config when the author flags it, and stays on the graph when the
// author does not. A value field differs only in having no edge to be wired by, so
// it has no other route to the node - the runtime falls back to the field's
// declared default, which is why the unchecked state is a choice about the profile
// rather than about whether the node gets a value.
//
// It renders as a label wrapping its own checkbox: a click anywhere on the text
// toggles it, and a caller placing it inside a fold trigger is the one thing that
// must not happen, because the click would also collapse the card.
export function SurfaceToggle({ checked, onChange }: SurfaceToggleProps) {
  return (
    <Tooltip content={SURFACE_HINT} side="top">
      <label className="surface-toggle">
        <input
          type="checkbox"
          checked={checked}
          onChange={(event) => onChange(event.target.checked)}
        />
        <span>To Config</span>
      </label>
    </Tooltip>
  );
}
