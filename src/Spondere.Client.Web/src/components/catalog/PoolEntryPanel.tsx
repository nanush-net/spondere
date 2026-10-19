import { useState } from "react";
import { ChevronDown, ChevronRight, Info, Plus, Trash2, X } from "lucide-react";

import { Badge } from "../ui/Badge";
import { Button } from "../ui/Button";
import { EditableName } from "../ui/EditableName";
import { IconButton } from "../ui/IconButton";
import { Tooltip } from "../ui/Tooltip";
import { useAddPoolEntry, useRenamePool, useUpdatePoolEntry } from "../../queries/usePoolMutations";
import type { PoolEntryDto, PoolEntryFieldDto } from "../../types/wire";
import type { PoolGroup } from "../../queries/usePools";
import type { PendingDelete } from "./CatalogPools";

interface PoolEntryPanelProps {
  group: PoolGroup;
  fields: PoolEntryFieldDto[];
  onRequestDelete: (pending: PendingDelete) => void;
}

// The right panel: one pool's entries.
//
// The pool's own identity sits in a header - name, scope, count, delete - so the
// surface always says which pool you are editing. Below it, entries as a table;
// a row expands into that entry's form, which is one level of expansion and has
// the width the stacked layout never gave it.
export function PoolEntryPanel({ group, fields, onRequestDelete }: PoolEntryPanelProps) {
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
              tone={pool.poolType === "Server" ? "info" : "neutral"}
              shape="tag"
              tooltip={
                pool.poolType === "Server"
                  ? "Server scope: shared across every instance on this machine."
                  : "Local scope: this machine only."
              }
            >
              {pool.poolType}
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
          <AddEntryForm poolId={pool.id} fields={fields} onClose={() => setAdding(false)} />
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
                  fields={fields}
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
  fields: PoolEntryFieldDto[];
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
  fields,
  entry,
  expanded,
  onToggle,
  onRequestDelete,
}: PoolEntryRowProps) {
  const updateEntry = useUpdatePoolEntry();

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
            onChangeId={setId}
            onChangeValue={(key, value) =>
              setValues((current) => ({ ...current, [key]: value }))
            }
          />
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
  onChangeId: (id: string) => void;
  onChangeValue: (key: string, value: string) => void;
}

// An entry's editable fields. The id is the entry's identity; every other field
// comes from the type's declaration, so the user sees labelled inputs and never
// enters a raw property key. A type's field set is its whole entry contract, so
// a key outside it is never offered and never survives a save.
function EntryFields({ id, fields, values, onChangeId, onChangeValue }: EntryFieldsProps) {
  return (
    <div className="pool-fields">
      <label className="pool-field pool-field--wide">
        <span className="pool-field-label">Entry id</span>
        <input
          className="pool-input"
          value={id}
          placeholder="llama3-local"
          onChange={(event) => onChangeId(event.target.value)}
        />
      </label>

      {fields.map((field) => (
        <FieldInput
          key={field.key}
          field={field}
          value={values[field.key] ?? ""}
          onChange={(value) => onChangeValue(field.key, value)}
        />
      ))}
    </div>
  );
}

interface FieldInputProps {
  field: PoolEntryFieldDto;
  value: string;
  onChange: (value: string) => void;
}

// One declared property. The widget comes from the type's declaration, so a
// prompt body renders as a textarea and a short id as a single line. A long-form
// field takes the full width of the form; the short ones sit two to a row.
function FieldInput({ field, value, onChange }: FieldInputProps) {
  const isLongForm = field.widget === "MdBox";

  const input = isLongForm ? (
    <textarea
      className="pool-input pool-textarea"
      value={value}
      placeholder={field.placeholder ?? undefined}
      rows={4}
      onChange={(event) => onChange(event.target.value)}
    />
  ) : (
    <input
      className="pool-input"
      value={value}
      placeholder={field.placeholder ?? undefined}
      onChange={(event) => onChange(event.target.value)}
    />
  );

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

// --- Add entry ---

// The add form. Adding closes it - the entry appears in the table below, which is
// the confirmation that the action landed, and the same behaviour the create-pool
// form has. Clear empties the fields without closing; Cancel closes.
function AddEntryForm({
  poolId,
  fields,
  onClose,
}: {
  poolId: string;
  fields: PoolEntryFieldDto[];
  onClose: () => void;
}) {
  const [id, setId] = useState("");
  const [values, setValues] = useState<EntryValues>({});
  const addEntry = useAddPoolEntry();

  const canAdd = isComplete(id, fields, values);

  const handleAdd = () => {
    if (!canAdd) return;
    addEntry.mutate({ poolId, entry: toEntry(id, fields, values) });
    setId("");
    setValues({});
    onClose();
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
        onChangeId={setId}
        onChangeValue={(key, value) => setValues((current) => ({ ...current, [key]: value }))}
      />

      <div className="pool-entry-body-actions">
        <Button size="s" variant="solid" tone="primary" onClick={handleAdd} disabled={!canAdd}>
          Add entry
        </Button>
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
