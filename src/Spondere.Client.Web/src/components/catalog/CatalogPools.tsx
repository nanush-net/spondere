import * as Collapsible from "@radix-ui/react-collapsible";
import { useState } from "react";
import { ChevronRight, Info, Plus, Trash2, X } from "lucide-react";
import { Badge } from "../ui/Badge";
import { EditableName } from "../ui/EditableName";
import { IconButton } from "../ui/IconButton";
import { Modal } from "../ui/Modal";
import { Tooltip } from "../ui/Tooltip";
import {
  usePoolTypes,
  usePoolsByType,
  type PoolGroup,
  type PoolTypeGroup,
} from "../../queries/usePools";
import {
  useAddPoolEntry,
  useCreatePool,
  useDeletePool,
  useRemovePoolEntry,
  useRenamePool,
  useUpdatePoolEntry,
} from "../../queries/usePoolMutations";
import type { PoolEntryDto, PoolEntryFieldDto } from "../../types/wire";

// A destructive action awaiting confirmation. Deleting a pool discards its
// entries, and removing an entry breaks any reference bound to it, so both ask
// first. The pane holds the pending action and owns the one dialog.
type PendingDelete =
  | { kind: "pool"; poolId: string; poolName: string; entryCount: number }
  | { kind: "entry"; poolId: string; poolName: string; entryId: string };

// Pools tab. Pools are runtime collections grouped by the graph type they hold;
// a type can own several, in either scope. The pane lists every pool, lets the
// user create, rename, and delete one, and edits entries through the fields the
// type declares, so a new pooled type needs no change here.
export function CatalogPools() {
  const { data: typeGroups, isLoading } = usePoolsByType();
  const { data: poolTypes, isLoading: typesLoading } = usePoolTypes();
  const [pendingDelete, setPendingDelete] = useState<PendingDelete | null>(null);
  const deletePool = useDeletePool();
  const removeEntry = useRemovePoolEntry();

  if (isLoading || typesLoading) {
    return <span className="catalog-empty">Loading…</span>;
  }

  const groups = typeGroups ?? [];
  const types = (poolTypes ?? []).map((type) => type.typeName);

  if (types.length === 0) {
    return <span className="catalog-empty">No pooled types.</span>;
  }

  const handleConfirmDelete = () => {
    if (pendingDelete === null) return;

    if (pendingDelete.kind === "pool")
      deletePool.mutate(pendingDelete.poolId);
    else
      removeEntry.mutate({
        poolId: pendingDelete.poolId,
        entryId: pendingDelete.entryId,
      });

    setPendingDelete(null);
  };

  return (
    <div className="catalog-list">
      <CreatePoolForm types={types} />

      {groups.map((group) => (
        <PoolTypeSection
          key={group.typeName}
          group={group}
          onRequestDelete={setPendingDelete}
        />
      ))}

      <Modal
        open={pendingDelete !== null}
        onClose={() => setPendingDelete(null)}
        title={pendingDelete?.kind === "pool" ? "Delete pool" : "Remove entry"}
        message={deleteMessage(pendingDelete)}
        buttons={[
          { label: "Cancel", onClick: () => setPendingDelete(null) },
          {
            label: pendingDelete?.kind === "pool" ? "Delete" : "Remove",
            tone: "danger",
            onClick: handleConfirmDelete,
          },
        ]}
      />
    </div>
  );
}

// What the confirmation says. The pool case names the entry loss, and the entry
// case names the references that stop resolving.
function deleteMessage(pending: PendingDelete | null): string {
  if (pending === null) return "";

  if (pending.kind === "pool") {
    const entries = `${pending.entryCount} ${pending.entryCount === 1 ? "entry" : "entries"}`;
    return `Delete pool '${pending.poolName}' and its ${entries}? Config references to those entries stop resolving.`;
  }

  return `Remove entry '${pending.entryId}' from '${pending.poolName}'? Config references to it stop resolving.`;
}

// --- Create pool ---

interface CreatePoolFormProps {
  types: string[];
}

// Create a pool: pick a pooled type, a scope, and a name. The type list comes
// from the type registry, so a type that gains pool support appears here with
// no change.
function CreatePoolForm({ types }: CreatePoolFormProps) {
  const [open, setOpen] = useState(false);
  const [typeName, setTypeName] = useState("");
  const [scope, setScope] = useState("Local");
  const [name, setName] = useState("");
  const createPool = useCreatePool();

  const effectiveType = typeName || types[0] || "";
  const canCreate = effectiveType.length > 0 && name.trim().length > 0;

  const handleCreate = () => {
    if (!canCreate) return;
    createPool.mutate({ typeName: effectiveType, scope, name: name.trim() });
    setName("");
    setOpen(false);
  };

  if (!open) {
    return (
      <button className="catalog-new-archetype" onClick={() => setOpen(true)}>
        <Plus size={14} />
        New Pool
      </button>
    );
  }

  return (
    <div className="pool-create">
      <div className="pool-create-row">
        <label className="pool-field">
          <span className="pool-field-label">Type</span>
          <select
            className="pool-manager-input"
            value={effectiveType}
            onChange={(event) => setTypeName(event.target.value)}
          >
            {types.map((type) => (
              <option key={type} value={type}>
                {type}
              </option>
            ))}
          </select>
        </label>
        <label className="pool-field">
          <span className="pool-field-label">Scope</span>
          <select
            className="pool-manager-input"
            value={scope}
            onChange={(event) => setScope(event.target.value)}
          >
            <option value="Local">Local</option>
            <option value="Server">Server</option>
          </select>
        </label>
      </div>
      <label className="pool-field">
        <span className="pool-field-label">Name</span>
        <input
          className="pool-manager-input"
          value={name}
          placeholder="Team models"
          autoFocus
          onChange={(event) => setName(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === "Enter") handleCreate();
          }}
        />
      </label>
      <div className="pool-manager-entry-actions">
        <button
          className="pool-manager-save-btn"
          onClick={handleCreate}
          disabled={!canCreate}
        >
          Create
        </button>
        <button className="pool-manager-cancel-btn" onClick={() => setOpen(false)}>
          Cancel
        </button>
      </div>
    </div>
  );
}

// --- One type's pools ---

interface PoolTypeSectionProps {
  group: PoolTypeGroup;
  onRequestDelete: (pending: PendingDelete) => void;
}

function PoolTypeSection({ group, onRequestDelete }: PoolTypeSectionProps) {
  return (
    <section className="pool-type-section">
      <header className="pool-type-header">
        <span className="pool-type-name">{group.typeName}</span>
        <span className="pool-type-count">
          {group.pools.length} {group.pools.length === 1 ? "pool" : "pools"}
        </span>
      </header>

      {group.pools.length === 0 && (
        <span className="catalog-empty catalog-empty--inline">
          No pools for this type.
        </span>
      )}

      {group.pools.length > 0 && (
        <div className="pool-manager-list">
          {group.pools.map((poolGroup) => (
            <PoolRow
              key={poolGroup.pool.id}
              group={poolGroup}
              fields={group.fields}
              onRequestDelete={onRequestDelete}
            />
          ))}
        </div>
      )}
    </section>
  );
}

// --- One pool ---

interface PoolRowProps {
  group: PoolGroup;
  fields: PoolEntryFieldDto[];
  onRequestDelete: (pending: PendingDelete) => void;
}

function PoolRow({ group, fields, onRequestDelete }: PoolRowProps) {
  const { pool, entries } = group;
  const renamePool = useRenamePool();
  const count = entries.length;

  return (
    <Collapsible.Root className="pool-manager-entry">
      <div className="pool-manager-entry-header">
        {/* The caret is the expand control. The name sits outside it so a
            double-click starts a rename instead of toggling the pool open. */}
        <Collapsible.Trigger className="pool-manager-entry-caret-btn">
          <ChevronRight className="pool-manager-entry-caret" size={12} />
        </Collapsible.Trigger>
        <span className="pool-manager-entry-info">
          <EditableName
            value={pool.name}
            className="pool-manager-entry-name"
            tooltip="Double-click to rename"
            onCommit={(next) => renamePool.mutate({ poolId: pool.id, name: next })}
          />
          <span className="pool-manager-entry-ids">
            {count} {count === 1 ? "entry" : "entries"}
          </span>
        </span>
      </div>

      <Badge tone={pool.poolType === "Server" ? "info" : "neutral"} shape="tag">
        {pool.poolType}
      </Badge>

      <IconButton
        icon={Trash2}
        tooltip="Delete pool"
        framed
        size={20}
        iconSize={12}
        onClick={() =>
          onRequestDelete({
            kind: "pool",
            poolId: pool.id,
            poolName: pool.name,
            entryCount: count,
          })
        }
      />

      <Collapsible.Content className="pool-manager-entry-body">
        <PoolEntryList
          poolId={pool.id}
          poolName={pool.name}
          fields={fields}
          entries={entries}
          onRequestDelete={onRequestDelete}
        />
      </Collapsible.Content>
    </Collapsible.Root>
  );
}

// --- Entries ---

interface PoolEntryListProps {
  poolId: string;
  poolName: string;
  fields: PoolEntryFieldDto[];
  entries: PoolEntryDto[];
  onRequestDelete: (pending: PendingDelete) => void;
}

function PoolEntryList({ poolId, poolName, fields, entries, onRequestDelete }: PoolEntryListProps) {
  return (
    <>
      <AddEntryForm poolId={poolId} fields={fields} />
      {entries.length === 0 && (
        <span className="catalog-empty catalog-empty--inline">No entries.</span>
      )}
      {entries.map((entry) => (
        <PoolEntryRow
          key={entry.id}
          poolId={poolId}
          poolName={poolName}
          fields={fields}
          entry={entry}
          onRequestDelete={onRequestDelete}
        />
      ))}
    </>
  );
}

// An entry's editable fields. The id is the entry's identity; every other field
// comes from the type's declaration, so the user sees labelled inputs and never
// enters a raw property key. A type's field set is its whole entry contract, so
// a key outside it is never offered and never survives a save.
interface EntryFieldsProps {
  id: string;
  fields: PoolEntryFieldDto[];
  values: Record<string, string>;
  onChangeId: (id: string) => void;
  onChangeValue: (key: string, value: string) => void;
}

function EntryFields({
  id,
  fields,
  values,
  onChangeId,
  onChangeValue,
}: EntryFieldsProps) {
  return (
    <>
      <label className="pool-field">
        <span className="pool-field-label">Pool entry id</span>
        <input
          className="pool-manager-input"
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
    </>
  );
}

interface FieldInputProps {
  field: PoolEntryFieldDto;
  value: string;
  onChange: (value: string) => void;
}

// One declared property. The widget comes from the type's declaration, so a
// prompt body renders as a textarea and a short id as a single line.
function FieldInput({ field, value, onChange }: FieldInputProps) {
  const input =
    field.widget === "MdBox" ? (
      <textarea
        className="pool-manager-input pool-manager-textarea"
        value={value}
        placeholder={field.placeholder ?? undefined}
        rows={4}
        onChange={(event) => onChange(event.target.value)}
      />
    ) : (
      <input
        className="pool-manager-input"
        value={value}
        placeholder={field.placeholder ?? undefined}
        onChange={(event) => onChange(event.target.value)}
      />
    );

  return (
    <div className="pool-field">
      <div className="pool-field-label-row">
        <span className="pool-field-label">
          {field.label}
          {field.required && <span className="config-field-required"> *</span>}
        </span>
        {field.tooltip && (
          <Tooltip content={field.tooltip} side="right" sideOffset={6} contentClassName="pool-field-tooltip">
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

// The add form for a pool. Stays open after an add so several entries can be
// entered in a row; the draft clears on success.
function AddEntryForm({ poolId, fields }: { poolId: string; fields: PoolEntryFieldDto[] }) {
  const [id, setId] = useState("");
  const [values, setValues] = useState<Record<string, string>>({});
  const addEntry = useAddPoolEntry();

  const canAdd = isComplete(id, fields, values);

  const handleAdd = () => {
    if (!canAdd) return;
    addEntry.mutate({ poolId, entry: toEntry(id, fields, values) });
    setId("");
    setValues({});
  };

  return (
    <div className="pool-entry-editor">
      <EntryFields
        id={id}
        fields={fields}
        values={values}
        onChangeId={setId}
        onChangeValue={(key, value) => setValues((current) => ({ ...current, [key]: value }))}
      />
      <div className="pool-manager-entry-actions">
        <button className="pool-manager-save-btn" onClick={handleAdd} disabled={!canAdd}>
          Add entry
        </button>
        <button
          className="pool-manager-cancel-btn"
          onClick={() => {
            setId("");
            setValues({});
          }}
        >
          Clear
        </button>
      </div>
    </div>
  );
}

interface PoolEntryRowProps {
  poolId: string;
  poolName: string;
  fields: PoolEntryFieldDto[];
  entry: PoolEntryDto;
  onRequestDelete: (pending: PendingDelete) => void;
}

// One entry, collapsed to its label and expanded to its editable fields. The
// label is the entry's display_name property when it carries one, else its id.
function PoolEntryRow({ poolId, poolName, fields, entry, onRequestDelete }: PoolEntryRowProps) {
  const [id, setId] = useState(entry.id);
  const [values, setValues] = useState<Record<string, string>>(() =>
    toValues(entry.properties),
  );

  const updateEntry = useUpdatePoolEntry();

  const label = entry.properties?.display_name ?? entry.id;
  // Save is meaningful only when the draft differs from the stored entry: an
  // unchanged draft would write the same entry back, so an active button there
  // reads as a pending change that does not exist.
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

  return (
    <Collapsible.Root className="pool-entry-row">
      <div className="pool-entry-row-header">
        <Collapsible.Trigger className="pool-manager-entry-caret-btn">
          <ChevronRight className="pool-manager-entry-caret" size={12} />
        </Collapsible.Trigger>
        <span className="pool-manager-entry-name">{label}</span>
        <span className="pool-manager-entry-ids">{entry.id}</span>
      </div>
      <Collapsible.Content className="pool-entry-row-body">
        <EntryFields
          id={id}
          fields={fields}
          values={values}
          onChangeId={setId}
          onChangeValue={(key, value) => setValues((current) => ({ ...current, [key]: value }))}
        />
        <div className="pool-manager-entry-actions">
          <button className="pool-manager-save-btn" onClick={handleSave} disabled={!canSave}>
            Save
          </button>
          <button className="pool-manager-cancel-btn" onClick={handleReset}>
            Reset
          </button>
          <button
            className="pool-manager-cancel-btn"
            onClick={() =>
              onRequestDelete({
                kind: "entry",
                poolId,
                poolName,
                entryId: entry.id,
              })
            }
          >
            <X size={12} /> Remove
          </button>
        </div>
      </Collapsible.Content>
    </Collapsible.Root>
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
