import { useState } from "react";
import { X, Info, ChevronRight } from "lucide-react";
import * as Collapsible from "@radix-ui/react-collapsible";
import {
  Tooltip,
  TooltipTrigger,
  TooltipPortal,
  TooltipContent,
  TooltipArrow,
} from "@radix-ui/react-tooltip";
import { usePoolEntries } from "../../queries/usePoolEntries";
import {
  useAddPoolEntry,
  useUpdatePoolEntry,
  useRemovePoolEntry,
} from "../../queries/usePoolMutations";
import type { PoolEntryDto } from "../../types/wire";

const MODELS_POOL = "spondere.models";

// Local model pool manager. A pool entry has three parts (D-CS-050):
//   Spondere model id  - PoolEntry.Id, the match key config references resolve
//                        against (e.g. "llama3-local").
//   Provider model id  - the exact name the provider endpoint expects on the
//                        wire (e.g. "llama3:latest"). Stored in Properties.
//   Display name       - a friendly label for the UI. Stored in Properties.
// Entries are editable (collapsible rows). The local pool is user-owned and
// per-device (D-CS-040).
export function PoolManager() {
  const [draft, setDraft] = useState<PoolValues>(emptyValues());

  const { data: entries, isLoading } = usePoolEntries(MODELS_POOL);
  const addEntry = useAddPoolEntry(MODELS_POOL);
  const updateEntry = useUpdatePoolEntry(MODELS_POOL);
  const removeEntry = useRemovePoolEntry(MODELS_POOL);

  const canAdd = draft.spondereId.trim().length > 0 && draft.providerId.trim().length > 0;

  const handleAdd = () => {
    if (!canAdd) return;
    addEntry.mutate(toEntry(draft));
    setDraft(emptyValues());
  };

  return (
    <div className="pool-manager">
      <div className="pool-manager-form">
        <PoolFields values={draft} onChange={setDraft} />
        <button
          className="pool-manager-add-btn"
          onClick={handleAdd}
          disabled={!canAdd}
        >
          Add model
        </button>
      </div>

      <div className="pool-manager-list">
        {isLoading && <span className="pool-manager-empty">Loading…</span>}
        {!isLoading && (entries ?? []).length === 0 && (
          <span className="pool-manager-empty">No models in the pool.</span>
        )}
        {(entries ?? []).map((entry) => (
          <PoolEntryRow
            key={entry.id}
            entry={entry}
            onUpdate={(originalId, next) => updateEntry.mutate({ originalId, entry: next })}
            onRemove={() => removeEntry.mutate(entry.id)}
          />
        ))}
      </div>
    </div>
  );
}

// --- Values shape shared by the add form and each editable row ---

interface PoolValues {
  spondereId: string;
  providerId: string;
  displayName: string;
}

function emptyValues(): PoolValues {
  return { spondereId: "", providerId: "", displayName: "" };
}

function valuesFromEntry(entry: PoolEntryDto): PoolValues {
  return {
    spondereId: entry.id,
    providerId: entry.properties?.provider_model_id ?? "",
    displayName: entry.properties?.display_name ?? "",
  };
}

function toEntry(values: PoolValues): PoolEntryDto {
  const properties: Record<string, string> = {
    provider_model_id: values.providerId.trim(),
  };
  if (values.displayName.trim()) properties.display_name = values.displayName.trim();
  return { id: values.spondereId.trim(), properties };
}

// The three labelled fields with info tooltips. Shared by the add form and the
// editable rows so both read and write the same shape.
function PoolFields({
  values,
  onChange,
}: {
  values: PoolValues;
  onChange: (values: PoolValues) => void;
}) {
  return (
    <>
      <PoolField
        label="Spondere model id"
        hint="The Spondere-side identity for this model. Config references match against this, so keep it stable - renaming it breaks existing references. Example: llama3-local"
        value={values.spondereId}
        placeholder="llama3-local"
        onChange={(v) => onChange({ ...values, spondereId: v })}
      />
      <PoolField
        label="Provider model id"
        hint="The exact model name the provider endpoint expects on the wire. This is what gets sent to the model server. Example: llama3:latest or meta-llama/Llama-3-8B-Instruct"
        value={values.providerId}
        placeholder="llama3:latest"
        onChange={(v) => onChange({ ...values, providerId: v })}
      />
      <PoolField
        label="Display name"
        hint="A friendly name shown in the UI wherever this model appears. Optional - falls back to the Spondere model id. Example: Llama 3 (local)"
        value={values.displayName}
        placeholder="Llama 3 (local)"
        onChange={(v) => onChange({ ...values, displayName: v })}
      />
    </>
  );
}

interface PoolFieldProps {
  label: string;
  hint: string;
  value: string;
  placeholder: string;
  onChange: (value: string) => void;
}

// A labelled text field with an info tooltip explaining what the field is.
function PoolField({ label, hint, value, placeholder, onChange }: PoolFieldProps) {
  return (
    <div className="pool-field">
      <div className="pool-field-label-row">
        <span className="pool-field-label">{label}</span>
        <Tooltip>
          <TooltipTrigger asChild>
            <button type="button" className="pool-field-info" aria-label={`About ${label}`}>
              <Info size={12} />
            </button>
          </TooltipTrigger>
          <TooltipPortal>
            <TooltipContent
              className="spondere-tooltip-content pool-field-tooltip"
              side="right"
              sideOffset={6}
            >
              {hint}
              <TooltipArrow className="spondere-tooltip-arrow" />
            </TooltipContent>
          </TooltipPortal>
        </Tooltip>
      </div>
      <input
        className="pool-manager-input"
        value={value}
        placeholder={placeholder}
        onChange={(e) => onChange(e.target.value)}
      />
    </div>
  );
}

// --- One editable pool entry, as a collapsible row ---

interface PoolEntryRowProps {
  entry: PoolEntryDto;
  onUpdate: (originalId: string, entry: PoolEntryDto) => void;
  onRemove: () => void;
}

function PoolEntryRow({ entry, onUpdate, onRemove }: PoolEntryRowProps) {
  const [values, setValues] = useState<PoolValues>(() => valuesFromEntry(entry));

  const displayName = entry.properties?.display_name ?? entry.id;
  const providerId = entry.properties?.provider_model_id ?? null;
  const canSave = values.spondereId.trim().length > 0 && values.providerId.trim().length > 0;

  const handleSave = () => {
    if (!canSave) return;
    onUpdate(entry.id, toEntry(values));
  };

  return (
    <Collapsible.Root className="pool-manager-entry">
      <Collapsible.Trigger className="pool-manager-entry-header">
        <ChevronRight className="pool-manager-entry-caret" size={12} />
        <span className="pool-manager-entry-info">
          <span className="pool-manager-entry-name">{displayName}</span>
          <span className="pool-manager-entry-ids">
            {entry.id}
            {providerId ? ` · ${providerId}` : ""}
          </span>
        </span>
      </Collapsible.Trigger>
      <button className="pool-manager-remove" onClick={onRemove}>
        <X size={12} />
      </button>
      <Collapsible.Content className="pool-manager-entry-body">
        <PoolFields values={values} onChange={setValues} />
        <div className="pool-manager-entry-actions">
          <button
            className="pool-manager-save-btn"
            onClick={handleSave}
            disabled={!canSave}
          >
            Save
          </button>
          <button
            className="pool-manager-cancel-btn"
            onClick={() => setValues(valuesFromEntry(entry))}
          >
            Reset
          </button>
        </div>
      </Collapsible.Content>
    </Collapsible.Root>
  );
}
