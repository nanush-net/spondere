import * as Select from "@radix-ui/react-select";
import { ChevronDown, Check } from "lucide-react";
import { usePoolGroups } from "../../queries/usePools";
import { Badge } from "../ui/Badge";
import type { PoolEntryDto } from "../../types/wire";

interface PoolEntryPickerProps {
  typeName: string;
  value: unknown;
  onChange: (value: unknown) => void;
}

// Every pool reference carries its entry id on the same property - the C#
// IPoolReference contract. The profile value is stored verbatim, so the key is
// that property's snake_case wire name. One key for every pool type means a new
// type needs no change here.
const REFERENCE_ID_KEY = "pool_entry_id";

// Pool-backed picker. Radix Select populated from every pool holding the type,
// grouped by pool and labelled with the pool's name and scope. Entry ids are
// unique across a type's pools, so the selection is one flat id even though the
// options are grouped. Emits the reference shape the profile carries - intent,
// not a resolved resource.
export function PoolEntryPicker({ typeName, value, onChange }: PoolEntryPickerProps) {
  const { data: groups, isLoading } = usePoolGroups(typeName);
  const selectedId = readEntryId(value);

  const handleChange = (id: string) => {
    onChange({ [REFERENCE_ID_KEY]: id });
  };

  const total = (groups ?? []).reduce((count, group) => count + group.entries.length, 0);

  return (
    <Select.Root value={selectedId ?? undefined} onValueChange={handleChange}>
      <Select.Trigger className="modelref-picker-trigger">
        <Select.Value placeholder={placeholderFor(isLoading, total)} />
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
            {(groups ?? []).map((group) => (
              <Select.Group key={group.pool.id}>
                <Select.Label className="modelref-picker-group-label">
                  <span>{group.pool.name}</span>
                  <Badge tone={group.pool.poolType === "Server" ? "info" : "neutral"} shape="tag">
                    {group.pool.poolType}
                  </Badge>
                </Select.Label>
                {group.entries.map((entry) => (
                  <Select.Item
                    key={entry.id}
                    value={entry.id}
                    className="modelref-picker-item"
                  >
                    <Select.ItemText>{displayNameOf(entry)}</Select.ItemText>
                    <Select.ItemIndicator className="modelref-picker-indicator">
                      <Check size={12} />
                    </Select.ItemIndicator>
                  </Select.Item>
                ))}
              </Select.Group>
            ))}
          </Select.Viewport>
        </Select.Content>
      </Select.Portal>
    </Select.Root>
  );
}

function placeholderFor(isLoading: boolean, entryCount: number): string {
  if (isLoading) return "Loading…";
  if (entryCount === 0) return "No pool entries - add one in the Pools tab";
  return "Select an entry";
}

// A pool entry's friendly label, falling back to its id.
function displayNameOf(entry: PoolEntryDto): string {
  return entry.properties?.display_name ?? entry.id;
}

// Reads the entry id from a reference-shaped value. The profile value is the
// reference, serialized with the C# IPoolReference's snake_case member name.
function readEntryId(value: unknown): string | null {
  if (typeof value === "string") return value;
  if (!value || typeof value !== "object") return null;

  const id = (value as Record<string, unknown>)[REFERENCE_ID_KEY];
  return typeof id === "string" && id.length > 0 ? id : null;
}
