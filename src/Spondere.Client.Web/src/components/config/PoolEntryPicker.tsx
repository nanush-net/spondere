import * as Select from "@radix-ui/react-select";
import { ChevronDown, Check } from "lucide-react";
import { usePoolGroups } from "../../queries/usePools";
import { Badge } from "../ui/Badge";
import type { PoolEntryDto } from "../../types/pools";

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

// The value that clears the selection. Radix Select has no null option, so
// "none" is an ordinary item that the change handler reads as a clear.
const NO_ENTRY = "__none__";

// Pool-backed picker. Radix Select populated from every pool holding the type,
// grouped by pool and labelled with the pool's name and scope. Emits the
// reference shape the profile carries - intent, not a resolved resource.
//
// The id it emits is qualified with the pool's scope, because the same entry id
// can exist in both scopes and the scope is what makes a reference unambiguous.
// Selection is therefore keyed by the qualified id, not the bare one.
export function PoolEntryPicker({ typeName, value, onChange }: PoolEntryPickerProps) {
  const { data: groups, isLoading } = usePoolGroups(typeName);
  const selectedId = readEntryId(value);

  // Clearing emits null, not a reference with an empty id: a reference naming no
  // entry is a value the resolver would validate and reject. Null is the absence
  // of a value, which is what clearing means.
  const handleChange = (qualifiedId: string) => {
    onChange(qualifiedId === NO_ENTRY ? null : { [REFERENCE_ID_KEY]: qualifiedId });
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
            {/* Clearing sits above the entries: it applies to the value, not to
                any one pool, so it does not belong inside a group. */}
            <Select.Item value={NO_ENTRY} className="modelref-picker-item">
              <Select.ItemText>None</Select.ItemText>
              <Select.ItemIndicator className="modelref-picker-indicator">
                <Check size={12} />
              </Select.ItemIndicator>
            </Select.Item>
            {(groups ?? []).map((group) => (
              <Select.Group key={group.pool.id}>
                <Select.Label className="modelref-picker-group-label">
                  <span>{group.pool.name}</span>
                  <Badge tone={group.pool.componentScope === "Server" ? "info" : "neutral"} shape="tag">
                    {group.pool.componentScope}
                  </Badge>
                </Select.Label>
                {group.entries.map((entry) => (
                  <Select.Item
                    key={`${group.pool.componentScope}/${entry.id}`}
                    value={qualify(group.pool.componentScope, entry.id)}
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

// The qualified form of an entry id: scope prefix and a slash, the same shape
// the C# side parses. Kept here as a string rather than imported, because the
// browser has no reference to the C# helper and the format is one character.
function qualify(componentScope: string, entryId: string): string {
  return `${componentScope.toLowerCase()}/${entryId}`;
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
