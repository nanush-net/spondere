import { useMemo, useState } from "react";
import { ChevronDown, ChevronRight, Plus, Trash2 } from "lucide-react";
import { Badge } from "../ui/Badge";
import { Button } from "../ui/Button";
import { EditableName } from "../ui/EditableName";
import { IconButton } from "../ui/IconButton";
import { Modal } from "../ui/Modal";
import { usePoolTypes, usePoolsByType, type PoolGroup, type PoolTypeGroup } from "../../queries/usePools";
import { useCreatePool, useDeletePool, useRemovePoolEntry, useRenamePool } from "../../queries/usePoolMutations";
import { PoolEntryPanel } from "./PoolEntryPanel";
import { cx } from "../../lib/cx";

// A destructive action awaiting confirmation. Deleting a pool discards its
// entries, and removing an entry breaks any reference bound to it, so both ask
// first. The pane holds the pending action and owns the one dialog.
type PendingDelete =
  | { kind: "pool"; poolId: string; poolName: string; entryCount: number }
  | { kind: "entry"; poolId: string; poolName: string; entryId: string };

// Pools viewport body. Pools are runtime collections grouped by the graph type
// they hold, and a type can own several across both scopes - so this is a
// collection of collections, which a single flat surface cannot show without
// nesting an expander inside an expander.
//
// The surface splits instead: the inventory on the left (types, then their
// pools), the selected pool's entries on the right. Two levels, side by side,
// with no expander inside an expander - and the entry forms get the width they
// never had in a stacked column.
export function CatalogPools() {
  const { data: typeGroups, isLoading } = usePoolsByType();
  const { data: poolTypes, isLoading: typesLoading } = usePoolTypes();
  const [pendingDelete, setPendingDelete] = useState<PendingDelete | null>(null);
  // Null means "nothing chosen yet": the first pool is selected by derivation,
  // so the right side is never empty on arrival and a deleted pool falls back
  // to whatever is first rather than to a blank panel.
  const [chosenPoolId, setChosenPoolId] = useState<string | null>(null);
  const deletePool = useDeletePool();
  const removeEntry = useRemovePoolEntry();

  const groups = typeGroups ?? [];
  const types = (poolTypes ?? []).map((type) => type.typeName);

  // Every pool across every type, flattened for selection.
  const allPools = useMemo(
    () =>
      groups.flatMap((group) =>
        group.pools.map((pool) => ({
          ...pool,
          fields: group.fields,
          entryIdPlaceholder: group.entryIdPlaceholder,
        })),
      ),
    [groups],
  );

  const selected = allPools.find((pool) => pool.pool.id === chosenPoolId) ?? allPools[0] ?? null;

  const handleConfirmDelete = () => {
    if (pendingDelete === null) return;

    if (pendingDelete.kind === "pool") {
      deletePool.mutate(pendingDelete.poolId);
      // The deleted pool cannot stay selected; dropping the choice falls back to
      // the first remaining pool.
      if (chosenPoolId === pendingDelete.poolId) setChosenPoolId(null);
    } else {
      removeEntry.mutate({ poolId: pendingDelete.poolId, entryId: pendingDelete.entryId });
    }

    setPendingDelete(null);
  };

  if (isLoading || typesLoading) {
    return <span className="catalog-empty">Loading…</span>;
  }

  if (types.length === 0) {
    return <span className="catalog-empty">No pooled types.</span>;
  }

  return (
    <div className="pools-surface">
      <PoolInventory
        groups={groups}
        types={types}
        selectedPoolId={selected?.pool.id ?? null}
        onSelect={setChosenPoolId}
        onRequestDelete={setPendingDelete}
      />

      {selected ? (
        <PoolEntryPanel
          group={selected}
          fields={selected.fields}
          entryIdPlaceholder={selected.entryIdPlaceholder}
          onRequestDelete={setPendingDelete}
        />
      ) : (
        <section className="pools-detail">
          <div className="pools-detail-body">
            <span className="catalog-empty">No pool selected.</span>
          </div>
        </section>
      )}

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

// --- Inventory (left) ---

interface PoolInventoryProps {
  groups: PoolTypeGroup[];
  types: string[];
  selectedPoolId: string | null;
  onSelect: (poolId: string) => void;
  onRequestDelete: (pending: PendingDelete) => void;
}

// The left panel: every type with its pools, one selectable row each. Selecting
// changes what the right panel shows; nothing expands here, so the panel stays a
// stable index of what exists.
function PoolInventory({
  groups,
  types,
  selectedPoolId,
  onSelect,
  onRequestDelete,
}: PoolInventoryProps) {
  const [creating, setCreating] = useState(false);
  // Which type groups are collapsed. A type group is the unit that grows without
  // bound - a type can own any number of pools - so collapsing belongs there.
  // Pools themselves stay flat: a pool row is one line of information, and
  // hiding it behind a caret would cost a click to learn nothing more.
  const [collapsedTypeNames, setCollapsedTypeNames] = useState<string[]>([]);
  const totalPools = groups.reduce((count, group) => count + group.pools.length, 0);

  const toggleTypeCollapsed = (typeName: string) =>
    setCollapsedTypeNames((current) =>
      current.includes(typeName)
        ? current.filter((name) => name !== typeName)
        : [...current, typeName],
    );

  return (
    <aside className="pools-inventory">
      <header className="pools-inventory-header">
        <span className="pools-inventory-title">Pools</span>
        <span className="pools-inventory-count">{totalPools}</span>
        <Button
          size="s"
          variant="ghost"
          icon={Plus}
          onClick={() => setCreating((open) => !open)}
          className="pools-inventory-action"
        >
          New pool
        </Button>
      </header>

      <div className="pools-inventory-body">
        {creating && <CreatePoolForm types={types} onClose={() => setCreating(false)} />}

        <div className="pools-inventory-list">
          {groups.map((group) => (
            <PoolTypeGroupSection
              key={group.typeName}
              group={group}
              selectedPoolId={selectedPoolId}
              onSelect={onSelect}
              onRequestDelete={onRequestDelete}
              collapsed={collapsedTypeNames.includes(group.typeName)}
              onToggleCollapsed={() => toggleTypeCollapsed(group.typeName)}
            />
          ))}
        </div>
      </div>
    </aside>
  );
}

interface PoolTypeGroupSectionProps {
  group: PoolTypeGroup;
  selectedPoolId: string | null;
  onSelect: (poolId: string) => void;
  onRequestDelete: (pending: PendingDelete) => void;
  collapsed: boolean;
  onToggleCollapsed: () => void;
}

// One type and its pools. The whole header is the collapse control: it names the
// group, carries how many pools are under it, and folds the group away. The
// count stays visible while collapsed, so a folded type still says what it holds.
function PoolTypeGroupSection({
  group,
  selectedPoolId,
  onSelect,
  onRequestDelete,
  collapsed,
  onToggleCollapsed,
}: PoolTypeGroupSectionProps) {
  return (
    <div className={`pool-group${collapsed ? " pool-group--collapsed" : ""}`}>
      <button
        className="pool-group-header"
        onClick={onToggleCollapsed}
        aria-expanded={!collapsed}
      >
        <span className="pool-group-caret" aria-hidden="true">
          {collapsed ? <ChevronRight size={13} /> : <ChevronDown size={13} />}
        </span>
        {/* The type's own label, so a type can read "Endpoints" rather than
            "EndpointRef". The type name stays the key everything else uses. */}
        <span className="pool-group-name">{group.displayName || humanizeTypeName(group.typeName)}</span>
        <span className="pool-group-count">
          {group.pools.length} {group.pools.length === 1 ? "pool" : "pools"}
        </span>
      </button>

      {!collapsed && group.pools.length === 0 && (
        <span className="pool-group-empty">No pools</span>
      )}

      {!collapsed &&
        group.pools.map((poolGroup) => (
          <PoolInventoryRow
            key={poolGroup.pool.id}
            group={poolGroup}
            selected={selectedPoolId === poolGroup.pool.id}
            onSelect={() => onSelect(poolGroup.pool.id)}
            onRequestDelete={onRequestDelete}
          />
        ))}
    </div>
  );
}

// A type name is machine text: "ModelRef", "StringValue". Split on the capitals
// and space the words, so a heading reads as a name rather than as an
// identifier. An acronym stays intact ("LLMRef" -> "LLM Ref") and a name with no
// capitals is returned as-is.
export function humanizeTypeName(typeName: string): string {
  return typeName
    .replace(/([a-z0-9])([A-Z])/g, "$1 $2")
    .replace(/([A-Z]+)([A-Z][a-z])/g, "$1 $2");
}

interface PoolInventoryRowProps {
  group: PoolGroup;
  selected: boolean;
  onSelect: () => void;
  onRequestDelete: (pending: PendingDelete) => void;
}

// One pool row: its name, its scope, how many entries it holds, and the action
// that deletes it. Deleting belongs to the pool, so the control lives on the
// pool's own row - not in the panel that happens to be showing its entries.
//
// The name is renamed in place, so a double-click there does not select; the
// rest of the row does.
function PoolInventoryRow({
  group,
  selected,
  onSelect,
  onRequestDelete,
}: PoolInventoryRowProps) {
  const { pool, entries } = group;
  const renamePool = useRenamePool();
  const count = entries.length;

  return (
    <div className={cx("pool-card", selected && "pool-card--selected")}>
      <div
        className="pool-row"
        onClick={onSelect}
        role="button"
        tabIndex={0}
        aria-current={selected}
        onKeyDown={(event) => {
          if (event.key === "Enter" || event.key === " ") {
            event.preventDefault();
            onSelect();
          }
        }}
      >
        <span className="pool-row-name" onClick={(event) => event.stopPropagation()}>
          <EditableName
            value={pool.name}
            className="pool-row-name-text"
            tooltip="Double-click to rename"
            onCommit={(next) => renamePool.mutate({ poolId: pool.id, name: next })}
          />
        </span>

        <Badge
          tone={pool.poolType === "Server" ? "info" : "neutral"}
          shape="tag"
          className="pool-row-scope"
          tooltip={
            pool.poolType === "Server"
              ? "Server scope: shared across every instance on this machine."
              : "Local scope: this machine only."
          }
        >
          {pool.poolType}
        </Badge>

        <span className="pool-row-count">{count}</span>

        <div className="pool-row-actions" onClick={(event) => event.stopPropagation()}>
          <IconButton
            icon={Trash2}
            tooltip="Delete pool"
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
        </div>
      </div>
    </div>
  );
}

// --- Create pool ---

interface CreatePoolFormProps {
  types: string[];
  onClose: () => void;
}

// Create a pool: pick a pooled type, a scope, and a name. The type list comes
// from the type registry, so a type that gains pool support appears here with no
// change. Stacked, because it lives in the inventory column and a modal for
// three fields would be heavier than the job.
//
// Creating closes the form - the pool appears in the list below it, which is the
// confirmation that the action landed. Clear empties the fields without
// closing; Cancel closes.
function CreatePoolForm({ types, onClose }: CreatePoolFormProps) {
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
    onClose();
  };

  const handleClear = () => {
    setTypeName("");
    setScope("Local");
    setName("");
  };

  return (
    <div className="pool-create">
      <label className="pool-field">
        <span className="pool-field-label">Type</span>
        <select
          className="pool-input"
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
          className="pool-input"
          value={scope}
          onChange={(event) => setScope(event.target.value)}
        >
          <option value="Local">Local</option>
          <option value="Server">Server</option>
        </select>
      </label>

      <label className="pool-field">
        <span className="pool-field-label">Name</span>
        <input
          className="pool-input"
          value={name}
          placeholder="Team models"
          autoFocus
          onChange={(event) => setName(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === "Enter") handleCreate();
            if (event.key === "Escape") onClose();
          }}
        />
      </label>

      <div className="pool-create-actions">
        <Button size="s" variant="solid" tone="primary" onClick={handleCreate} disabled={!canCreate}>
          Create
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

// Re-exported for the entry panel's delete request, so the pending action has
// one type across both halves of the surface.
export type { PendingDelete };
