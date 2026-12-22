import { useEffect, useState } from "react";
import * as Select from "@radix-ui/react-select";
import { Check, ChevronDown, ChevronRight, Info, Plus, Trash2, X } from "lucide-react";

import { Badge } from "../ui/Badge";
import { Button } from "../ui/Button";
import { EditableName } from "../ui/EditableName";
import { IconButton } from "../ui/IconButton";
import { Tooltip } from "../ui/Tooltip";
import { PoolEntryPicker } from "../config/PoolEntryPicker";
import { ProviderSecretField } from "./ProviderSecretField";
import { useFolderPicker } from "../projects/useFolderPicker";
import { FileSystemPickerModal } from "../projects/FileSystemPickerModal";
import { useAddPoolEntry, useRenamePool, useUpdatePoolEntry } from "../../queries/usePoolMutations";
import { useAdapterKeys } from "../../queries/usePools";
import { useFetchProviderModels } from "../../queries/useProviderModels";
import type { ModelListResultDto, PoolEntryDto, PoolEntryFieldDto } from "../../types/pools";
import type { PoolGroup } from "../../queries/usePools";
import type { PendingDelete } from "./CatalogPools";

// The type name of the provider pool. The C# type is the pool key, so this is
// the identity - not the display label the pane shows.
const PROVIDER_TYPE_NAME = "ProviderRef";

interface PoolEntryPanelProps {
  group: PoolGroup;
  fields: PoolEntryFieldDto[];
  // The example id this pool's type shows. Declared by the type, so the field
  // teaches what an id looks like instead of the UI inventing an example.
  entryIdPlaceholder: string;
  onRequestDelete: (pending: PendingDelete) => void;
}

// The right panel: one pool's entries.
//
// The pool's own identity sits in a header - name, scope, count, delete - so the
// surface always says which pool you are editing. Below it, entries as a table;
// a row expands into that entry's form, which is one level of expansion and has
// the width the stacked layout never gave it.
export function PoolEntryPanel({
  group,
  fields,
  entryIdPlaceholder,
  onRequestDelete,
}: PoolEntryPanelProps) {
  const { pool, entries } = group;
  const renamePool = useRenamePool();
  const [adding, setAdding] = useState(false);
  // The entry whose form is open. Only one at a time: two open forms in the same
  // panel would compete for the same vertical space and neither would be the one
  // you are working in.
  const [expandedEntryId, setExpandedEntryId] = useState<string | null>(null);

  return (
    <section className="pools-detail">
      <header className="pools-detail-header">
        <div className="pools-detail-identity">
          {/* The pool's name, renamed in place - the same gesture as the pool's
              row in the inventory, so the two surfaces agree. The pool id is
              immutable, so a rename changes the display label only and every
              reference keeps resolving. */}
          <EditableName
            value={pool.name}
            className="pools-detail-title"
            tooltip="Double-click to rename"
            onCommit={(next) => renamePool.mutate({ poolId: pool.id, name: next })}
          />
          <div className="pools-detail-meta">
            <Badge
              tone={pool.componentScope === "Server" ? "info" : "neutral"}
              shape="tag"
              tooltip={
                pool.componentScope === "Server"
                  ? "Server scope: shared across every instance on this machine."
                  : "Client scope: this machine only."
              }
            >
              {pool.componentScope}
            </Badge>
            <span className="pools-detail-type">{pool.typeName}</span>
            <span className="pools-detail-count">
              {entries.length} {entries.length === 1 ? "entry" : "entries"}
            </span>
          </div>
        </div>

        {/* The pool's own delete lives on its row in the inventory - it is an
            action on the pool, not on the entries this panel shows. */}
        <div className="pools-detail-actions">
          <Button
            size="s"
            variant="ghost"
            icon={Plus}
            onClick={() => setAdding((open) => !open)}
          >
            New entry
          </Button>
        </div>
      </header>

      <div className="pools-detail-body">
        {/* The add form opens from the button and stays open after an add, so
            several entries can be entered in a row without reopening it. */}
        {adding && (
          <AddEntryForm
            poolId={pool.id}
            fields={fields}
            entryIdPlaceholder={entryIdPlaceholder}
            onClose={() => setAdding(false)}
          />
        )}

        {entries.length === 0 && (
          <span className="catalog-empty">
            No entries yet. {adding ? "Add one above." : "Use New entry to add one."}
          </span>
        )}

        {entries.length > 0 && (
          <div className="pool-entry-table">
            <div className="pool-entry-table-head">
              <span />
              <span>Entry</span>
              <span>Id</span>
              <span />
              <span />
            </div>

            <div className="pool-entry-list">
              {entries.map((entry) => (
                <PoolEntryRow
                  key={entry.id}
                  poolId={pool.id}
                  poolName={pool.name}
                  poolTypeName={pool.typeName}
                  fields={fields}
                  entryIdPlaceholder={entryIdPlaceholder}
                  entry={entry}
                  expanded={expandedEntryId === entry.id}
                  onToggle={() =>
                    setExpandedEntryId((current) => (current === entry.id ? null : entry.id))
                  }
                  onRequestDelete={onRequestDelete}
                />
              ))}
            </div>
          </div>
        )}
      </div>
    </section>
  );
}

// --- One entry ---

interface PoolEntryRowProps {
  poolId: string;
  poolName: string;
  poolTypeName: string;
  fields: PoolEntryFieldDto[];
  entryIdPlaceholder: string;
  entry: PoolEntryDto;
  expanded: boolean;
  onToggle: () => void;
  onRequestDelete: (pending: PendingDelete) => void;
}

// One entry: its display name and its id, then - expanded - its editable fields.
// The header is the click target for the toggle, and the form inside owns its own
// gestures.
function PoolEntryRow({
  poolId,
  poolName,
  poolTypeName,
  fields,
  entryIdPlaceholder,
  entry,
  expanded,
  onToggle,
  onRequestDelete,
}: PoolEntryRowProps) {
  const updateEntry = useUpdatePoolEntry();
  // A provider entry is the only kind that carries a credential.
  const isProviderPool = poolTypeName === PROVIDER_TYPE_NAME;

  const [id, setId] = useState(entry.id);
  const [values, setValues] = useState<EntryValues>(() => toValues(entry.properties));

  const displayName = entry.properties?.display_name ?? "";
  const canSave = isComplete(id, fields, values) && isChanged(entry, id, fields, values);

  const handleSave = () => {
    if (!canSave) return;
    updateEntry.mutate({
      poolId,
      originalId: entry.id,
      entry: toEntry(id, fields, values),
    });
  };

  const handleReset = () => {
    setId(entry.id);
    setValues(toValues(entry.properties));
  };

  const handleRemove = () => {
    onRequestDelete({ kind: "entry", poolId, poolName, entryId: entry.id });
  };

  return (
    <div className={`pool-entry${expanded ? " pool-entry--expanded" : ""}`}>
      <div
        className="pool-entry-header"
        onClick={onToggle}
        role="button"
        tabIndex={0}
        aria-expanded={expanded}
        onKeyDown={(event) => {
          if (event.key === "Enter" || event.key === " ") {
            event.preventDefault();
            onToggle();
          }
        }}
      >
        <span className="pool-entry-caret" aria-hidden="true">
          {expanded ? <ChevronDown size={12} /> : <ChevronRight size={12} />}
        </span>

        {/* The display name is what a person calls the entry; the id is what a
            graph binds to. Both are shown, in different columns, because they
            answer different questions - and an entry without a display name
            shows nothing there rather than repeating its id. The name is edited
            through the form, not in place: the form is the entry's one editing
            surface, so the row header only expands it. */}
        <span className="pool-entry-name">{displayName}</span>
        <span className="pool-entry-id">{entry.id}</span>
        <span />

        <div className="pool-entry-actions" onClick={(event) => event.stopPropagation()}>
          <IconButton
            icon={Trash2}
            tooltip="Remove entry"
            size={20}
            iconSize={12}
            onClick={handleRemove}
          />
        </div>
      </div>

      {expanded && (
        <div className="pool-entry-body">
          <EntryFields
            id={id}
            fields={fields}
            values={values}
            entryIdPlaceholder={entryIdPlaceholder}
            onChangeId={setId}
            onChangeValue={(key, value) =>
              setValues((current) => ({ ...current, [key]: value }))
            }
          />
          {/* The credential is not a declared field: it lives outside the pool, and
              the host never returns its value. Only a saved entry has an id to
              attach one to. */}
          {isProviderPool && entry.id.length > 0 && (
            <ProviderSecretField poolId={poolId} providerEntryId={entry.id} />
          )}
          <div className="pool-entry-body-actions">
            <Button size="s" variant="solid" tone="primary" onClick={handleSave} disabled={!canSave}>
              Save
            </Button>
            <Button size="s" variant="ghost" onClick={handleReset}>
              Reset
            </Button>
            <Button size="s" variant="ghost" tone="danger" icon={X} onClick={handleRemove}>
              Remove
            </Button>
            {updateEntry.isError && (
              <span className="pool-field-error">{updateEntry.error.message}</span>
            )}
          </div>
        </div>
      )}
    </div>
  );
}

// --- Entry fields ---

interface EntryFieldsProps {
  id: string;
  fields: PoolEntryFieldDto[];
  values: EntryValues;
  entryIdPlaceholder: string;
  onChangeId: (id: string) => void;
  onChangeValue: (key: string, value: string) => void;
}

// An entry's editable fields. The id is the entry's identity; every other field
// comes from the type's declaration, so the user sees labelled inputs and never
// enters a raw property key. A type's field set is its whole entry contract, so
// a key outside it is never offered and never survives a save.
function EntryFields({
  id,
  fields,
  values,
  entryIdPlaceholder,
  onChangeId,
  onChangeValue,
}: EntryFieldsProps) {
  return (
    <div className="pool-fields">
      <label className="pool-field pool-field--wide">
        <span className="pool-field-label">Entry id</span>
        <input
          className="pool-input"
          value={id}
          placeholder={entryIdPlaceholder}
          onChange={(event) => onChangeId(event.target.value)}
        />
      </label>

      {fields.map((field) => (
        <FieldInput
          key={field.key}
          field={field}
          value={values[field.key] ?? ""}
          allValues={values}
          onChange={(value) => onChangeValue(field.key, value)}
        />
      ))}
    </div>
  );
}

interface FieldInputProps {
  field: PoolEntryFieldDto;
  value: string;
  allValues: EntryValues;
  onChange: (value: string) => void;
}

// One declared property. The widget comes from the type's declaration, so a
// prompt body renders as a textarea, a text passage renders as a resizable text
// box, a short id as a single line, a cross-pool reference as a picker over the
// target type's entries, and an adapter as a picker over the keys this host
// registered. A long-form field takes the full width of the form; the short
// ones sit two to a row.
function FieldInput({ field, value, allValues, onChange }: FieldInputProps) {
  const isLongForm = field.widget === "MdBox" || field.widget === "TextBox";

  let input;

  if (field.widget === "PoolEntry" && field.targetTypeName) {
    input = (
      <PoolEntryPicker
        typeName={field.targetTypeName}
        value={value.length > 0 ? { pool_entry_id: value } : null}
        onChange={(next) => onChange(entryIdOf(next))}
      />
    );
  } else if (field.widget === "AdapterKey") {
    input = <AdapterKeyPicker value={value} onChange={onChange} />;
  } else if (field.widget === "ModelList") {
    // The fetch targets the provider the entry names; the sibling field is the
    // one contract this widget relies on.
    input = (
      <ModelListInput
        value={value}
        onChange={onChange}
        providerRef={(allValues["provider_ref"] ?? "").trim()}
      />
    );
  } else if (field.widget === "FilePath") {
    input = <FilePathInput value={value} placeholder={field.placeholder ?? undefined} onChange={onChange} />;
  } else if (field.widget === "MdBox") {
    input = (
      <textarea
        className="pool-input pool-textarea"
        value={value}
        placeholder={field.placeholder ?? undefined}
        rows={4}
        onChange={(event) => onChange(event.target.value)}
      />
    );
  } else if (field.widget === "TextBox") {
    input = (
      <textarea
        className="text-box"
        value={value}
        placeholder={field.placeholder ?? undefined}
        rows={3}
        onChange={(event) => onChange(event.target.value)}
      />
    );
  } else {
    input = (
      <input
        className="pool-input"
        value={value}
        placeholder={field.placeholder ?? undefined}
        onChange={(event) => onChange(event.target.value)}
      />
    );
  }

  return (
    <div className={`pool-field${isLongForm ? " pool-field--wide" : ""}`}>
      <div className="pool-field-label-row">
        <span className="pool-field-label">
          {field.label}
          {field.required && <span className="config-field-required"> *</span>}
        </span>
        {field.tooltip && (
          <Tooltip
            content={field.tooltip}
            side="right"
            sideOffset={6}
            contentClassName="pool-field-tooltip"
          >
            <button type="button" className="pool-field-info" aria-label={`About ${field.label}`}>
              <Info size={12} />
            </button>
          </Tooltip>
        )}
      </div>
      {input}
    </div>
  );
}

// Reads the qualified entry id out of a pool reference value. The picker emits
// the reference shape; the field stores the id alone, because an entry property
// is a string.
function entryIdOf(value: unknown): string {
  if (!value || typeof value !== "object") return "";
  const id = (value as Record<string, unknown>).pool_entry_id;
  return typeof id === "string" ? id : "";
}

// A file path entry: a text box paired with a browse button. The button asks the
// machine for a file - the system dialog when it can, the in-browser picker when
// it cannot - and writes the chosen path into the field.
function FilePathInput({
  value,
  placeholder,
  onChange,
}: {
  value: string;
  placeholder?: string;
  onChange: (value: string) => void;
}) {
  const picker = useFolderPicker();

  const handleBrowse = async () => {
    const choice = await picker.pick({ kind: "file", title: "Choose a file", startPath: value || undefined });
    if (choice !== null) onChange(choice.path);
  };

  return (
    <>
      <div className="pool-filepath-row">
        <input
          className="pool-input"
          value={value}
          placeholder={placeholder}
          onChange={(event) => onChange(event.target.value)}
        />
        <Button size="s" variant="ghost" onClick={() => void handleBrowse()}>
          Browse
        </Button>
      </div>
      <FileSystemPickerModal
        open={picker.fallbackOpen}
        onClose={picker.closeFallback}
        title="Choose a file"
        mode="file"
        initialPath={picker.fallbackStartPath}
        onSelect={picker.resolveFallback}
      />
    </>
  );
}

// The adapter selector: exactly the keys this host registered, so an endpoint
// entry cannot name an adapter the process lacks. A host with one adapter shows
// the single option, which is still worth rendering - it states what the entry
// will use.
function AdapterKeyPicker({
  value,
  onChange,
}: {
  value: string;
  onChange: (value: string) => void;
}) {
  const { data: keys, isLoading } = useAdapterKeys();

  const placeholder = isLoading
    ? "Loading…"
    : (keys ?? []).length === 0
      ? "No adapters registered"
      : "Select an adapter";

  return (
    <Select.Root value={value || undefined} onValueChange={onChange}>
      <Select.Trigger className="modelref-picker-trigger">
        <Select.Value placeholder={placeholder} />
        <Select.Icon className="modelref-picker-icon">
          <ChevronDown size={13} />
        </Select.Icon>
      </Select.Trigger>
      <Select.Portal>
        <Select.Content className="modelref-picker-content" position="popper" sideOffset={4}>
          <Select.Viewport className="modelref-picker-viewport">
            {(keys ?? []).map((key) => (
              <Select.Item key={key} value={key} className="modelref-picker-item">
                <Select.ItemText>{key}</Select.ItemText>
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

// The provider model id is a combobox: the list is fetched automatically when a
// provider is picked (and on mount), the field filters it as you type, and it
// behaves like a search field - clicking away closes the list, focusing it
// again reopens the filtered list. Free text is always valid input, so the
// control degrades to a plain text box for providers with no list endpoint.
// The fetch runs on the host that holds the credential; the browser only ever
// sees ids.
function ModelListInput({
  value,
  onChange,
  providerRef,
}: {
  value: string;
  onChange: (value: string) => void;
  providerRef: string;
}) {
  const fetchModels = useFetchProviderModels();
  const [result, setResult] = useState<ModelListResultDto | null>(null);
  const [open, setOpen] = useState(false);

  const query = value.trim().toLowerCase();
  const offered =
    result?.outcome === "Ok"
      ? result.models.filter((id) => query.length === 0 || id.toLowerCase().includes(query))
      : [];

  // openOnSuccess: the list opens only when the user is interacting with the
  // field (focus retry); the background fetch on mount/provider change never
  // opens it.
  const runFetch = (ref: string, openOnSuccess: boolean) => {
    if (!ref || fetchModels.isPending) return;
    fetchModels.mutate(ref, {
      onSuccess: (outcome) => {
        setResult(outcome);
        setOpen(openOnSuccess && outcome.outcome === "Ok");
      },
      // A transport failure is reported like any other outcome, not thrown:
      // this field is a convenience over free text and never blocks it.
      onError: () => {
        setResult({ outcome: "Unreachable", models: [], reason: "The host did not answer." });
        setOpen(false);
      },
    });
  };

  // Auto-fetch whenever the chosen provider changes (mount included). The
  // effect resets the view so a stale list never shows for a different provider.
  useEffect(() => {
    setResult(null);
    setOpen(false);
    if (providerRef) runFetch(providerRef, false);
    // fetchModels is stable across renders; runFetch closes over the latest ref.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [providerRef]);

  return (
    <div className="model-list-input">
      <input
        className="pool-input"
        value={value}
        placeholder="llama3:latest"
        role="combobox"
        aria-expanded={open && result?.outcome === "Ok"}
        aria-autocomplete="list"
        onChange={(event) => {
          onChange(event.target.value);
          setOpen(true);
        }}
        onFocus={() => {
          if (result?.outcome === "Ok") {
            setOpen(true);
          } else if (providerRef && !fetchModels.isPending) {
            // No usable result yet (first focus, or the last fetch failed):
            // each focus is a retry. Focus with a good result just reopens the list.
            runFetch(providerRef, true);
          }
        }}
        onBlur={() => setOpen(false)}
        onKeyDown={(event) => {
          if (event.key === "Escape") setOpen(false);
        }}
      />

      {providerRef.length === 0 && (
        <p className="pool-field-hint">Choose a provider above to fetch its model list.</p>
      )}
      {fetchModels.isPending && (
        <p className="pool-field-hint">Fetching models…</p>
      )}
      {result && result.outcome !== "Ok" && (
        <p className="pool-field-hint">
          {result.reason ?? "The provider did not return a model list."} You can type the id instead.
        </p>
      )}
      {open && result?.outcome === "Ok" && (
        <ul className="model-list-list" role="listbox">
          {offered.length === 0 && <li className="model-list-option model-list-option--empty">No match</li>}
          {offered.map((id) => (
            <li key={id} role="option" aria-selected={id === value}>
              <button
                type="button"
                className="model-list-option"
                onMouseDown={(event) => {
                  event.preventDefault();
                  onChange(id);
                  setOpen(false);
                }}
              >
                {id}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

// --- Add entry ---

// The add form. Adding closes it - the entry appears in the table below, which is
// the confirmation that the action landed, and the same behaviour the create-pool
// form has. Clear empties the fields without closing; Cancel closes.
function AddEntryForm({
  poolId,
  fields,
  entryIdPlaceholder,
  onClose,
}: {
  poolId: string;
  fields: PoolEntryFieldDto[];
  entryIdPlaceholder: string;
  onClose: () => void;
}) {
  const [id, setId] = useState("");
  const [values, setValues] = useState<EntryValues>({});
  const addEntry = useAddPoolEntry();

  const canAdd = isComplete(id, fields, values);

  const handleAdd = () => {
    if (!canAdd) return;

    // The form closes only when the entry lands. A rejected entry - an unusable
    // id, a duplicate - leaves the draft in place with the reason under it,
    // rather than closing on a write that did not happen.
    addEntry.mutate(
      { poolId, entry: toEntry(id, fields, values) },
      {
        onSuccess: () => {
          setId("");
          setValues({});
          onClose();
        },
      },
    );
  };

  const handleClear = () => {
    setId("");
    setValues({});
  };

  return (
    <div className="pool-entry-create">
      <header className="pool-entry-create-header">
        <span className="pool-entry-create-title">New entry</span>
        <IconButton icon={X} tooltip="Close" size={20} iconSize={12} onClick={onClose} />
      </header>

      <EntryFields
        id={id}
        fields={fields}
        values={values}
        entryIdPlaceholder={entryIdPlaceholder}
        onChangeId={setId}
        onChangeValue={(key, value) => setValues((current) => ({ ...current, [key]: value }))}
      />

      <div className="pool-entry-body-actions">
        <Button size="s" variant="solid" tone="primary" onClick={handleAdd} disabled={!canAdd}>
          Add entry
        </Button>
        {addEntry.isError && (
          <span className="pool-field-error">{addEntry.error.message}</span>
        )}
        <Button size="s" variant="ghost" onClick={handleClear}>
          Clear
        </Button>
        <Button size="s" variant="ghost" onClick={onClose}>
          Cancel
        </Button>
      </div>
    </div>
  );
}

// --- Entry values ---

// An entry's property values, keyed by property key.
type EntryValues = Record<string, string>;

// Reads an entry's stored properties into the editable map.
function toValues(properties: Record<string, string> | null | undefined): EntryValues {
  return { ...(properties ?? {}) };
}

// Builds the entry to write from the draft. Only declared fields are written,
// so a property outside the type's field set can never reach the store; an
// empty optional field is omitted rather than stored as an empty string.
function toEntry(id: string, fields: PoolEntryFieldDto[], values: EntryValues): PoolEntryDto {
  const properties: Record<string, string> = {};

  for (const field of fields) {
    const value = values[field.key]?.trim() ?? "";
    if (value.length === 0) continue;
    properties[field.key] = value;
  }

  return {
    id: id.trim(),
    properties: Object.keys(properties).length === 0 ? null : properties,
  };
}

// Whether the draft can be written: it needs an id and every required field.
function isComplete(id: string, fields: PoolEntryFieldDto[], values: EntryValues): boolean {
  if (id.trim().length === 0) return false;

  return fields.every(
    (field) => !field.required || (values[field.key]?.trim() ?? "").length > 0,
  );
}

// Whether the draft differs from the stored entry, so a save would write
// something. Compares the entry the draft would produce against the stored one
// rather than the raw inputs, so whitespace and an omitted empty property read
// as unchanged - the same normalization the write applies.
function isChanged(
  entry: PoolEntryDto,
  id: string,
  fields: PoolEntryFieldDto[],
  values: EntryValues,
): boolean {
  const draft = toEntry(id, fields, values);
  if (draft.id !== entry.id) return true;

  const stored = entry.properties ?? {};
  const draftProperties = draft.properties ?? {};
  const keys = new Set([...Object.keys(stored), ...Object.keys(draftProperties)]);

  for (const key of keys) {
    if (stored[key] !== draftProperties[key]) return true;
  }

  return false;
}
