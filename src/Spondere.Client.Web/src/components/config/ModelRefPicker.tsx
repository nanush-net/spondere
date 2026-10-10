import * as Select from "@radix-ui/react-select";
import { ChevronDown, Check } from "lucide-react";
import { usePoolEntries } from "../../queries/usePoolEntries";
import type { ModelRef } from "../../types/wire";

interface ModelRefPickerProps {
  poolName: string;
  value: unknown;
  onChange: (value: unknown) => void;
}

// Pool-backed model picker. Radix Select populated from the pool entries query.
// Emits a ModelRef-shaped value (the reference the profile carries - intent,
// not a resolved resource, D-CS-017). Alpha: only the local pool is wired, so
// the reference pool type is "local" (D-CS-040).
export function ModelRefPicker({ poolName, value, onChange }: ModelRefPickerProps) {
  const { data: entries, isLoading } = usePoolEntries(poolName);
  const selectedId = readModelId(value);

  return (
    <Select.Root
      value={selectedId ?? undefined}
      onValueChange={(id: string) => onChange({ pool: "local", model_id: id })}
    >
      <Select.Trigger className="modelref-picker-trigger">
        <Select.Value placeholder={isLoading ? "Loading…" : "Select a model"} />
        <Select.Icon className="modelref-picker-icon">
          <ChevronDown size={13} />
        </Select.Icon>
      </Select.Trigger>
      <Select.Portal>
        <Select.Content
          className="modelref-picker-content"
          position="popper"
          sideOffset={4}
        >
          <Select.Viewport className="modelref-picker-viewport">
            {(entries ?? []).map((entry) => (
              <Select.Item
                key={entry.id}
                value={entry.id}
                className="modelref-picker-item"
              >
                <Select.ItemText>{entry.id}</Select.ItemText>
                <Select.ItemIndicator className="modelref-picker-indicator">
                  <Check size={12} />
                </Select.ItemIndicator>
              </Select.Item>
            ))}
          </Select.Viewport>
        </Select.Content>
      </Select.Portal>
    </Select.Root>
  );
}

// Reads the model id from a ModelRef-shaped value. The profile value is the
// reference, serialized with the C# ModelRef's snake_case shape ({ pool,
// model_id }) - the profile value is stored verbatim, so its keys must match
// the C# contract (ConfigResolver reads model_id).
function readModelId(value: unknown): string | null {
  if (typeof value === "string") return value;
  if (value && typeof value === "object" && "model_id" in value) {
    const id = (value as ModelRef).model_id;
    return typeof id === "string" ? id : null;
  }
  return null;
}
