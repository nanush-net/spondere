import { useState } from 'react';
import { ChevronDown, ChevronRight, File as FileIcon, Folder, FolderOpen, X } from 'lucide-react';
import { useQueryClient } from '@tanstack/react-query';
import { useHubs } from '../../connection/HubContext';
import { queryKeys } from '../../queries/keys';
import type { PathRule } from '../../types/entities';
import type { DirectoryListing } from '../../types/projects';
import { CollapsibleSection } from '../ui/CollapsibleSection';
import { Modal } from '../ui/Modal';
import { AddCard } from './AddCard';
import { useFolderPicker } from './useFolderPicker';
import { FileSystemPickerModal } from './FileSystemPickerModal';
import {
  LEVELS,
  applyCellEdit,
  buildTree,
  cellOf,
  morePermissiveDescendants,
  removeRules,
  replaceRule,
  type AccessLevel,
  type Axis,
  type DeclinePrompt,
  type TreeRow,
} from './fileAccessTree';

interface FileAccessSectionProps {
  projectId: string;
  rules: PathRule[];
}

// The project's filesystem rules, as a tree of folders.
//
// A rule carries a read cell and a write cell, and a row with no rule inherits from
// the nearest rule above it that covers its subtree. Inheritance is rendered, never
// stored: the store holds rules, and a path with no rule is a path the gate refuses.
//
// Every change goes back through the one write path. The browser never touches the
// policy file - it is a protected zone.
export function FileAccessSection({ projectId, rules }: FileAccessSectionProps) {
  const { policy: policyHub, projects: projectsHub } = useHubs();
  const queryClient = useQueryClient();
  const picker = useFolderPicker();

  const [listings, setListings] = useState<Record<string, DirectoryListing>>({});
  const [expanded, setExpanded] = useState<Record<string, boolean>>({});
  const [decline, setDecline] = useState<DeclinePrompt | null>(null);

  const tree = buildTree(rules, listings);

  const writeRules = async (next: PathRule[]) => {
    await policyHub.invoke('WritePathRules', projectId, next);
    await queryClient.invalidateQueries({ queryKey: queryKeys.pathRules(projectId) });
  };

  // A folder is listed the first time it opens. The listing comes from the client
  // process, which owns this machine's filesystem.
  const expand = async (path: string) => {
    const opening = expanded[path] !== true;
    setExpanded((current) => ({ ...current, [path]: opening }));

    if (!opening || listings[path] !== undefined) return;

    try {
      const listing = await projectsHub.invoke<DirectoryListing>('BrowseClientDirectory', path);
      setListings((current) => ({ ...current, [path]: listing }));
    } catch {
      // A folder that cannot be listed stays as the rule tree knows it. The tree is
      // still correct without the listing: it is the rules, not the disk.
    }
  };

  // A cell edit, with the invariant that a stricter parent over more permissive
  // children is the user's decision rather than a silent loss.
  const changeCell = async (row: TreeRow, axis: Axis, level: AccessLevel) => {
    if (level === 'Deny') {
      const descendants = morePermissiveDescendants(rules, row, axis, level);
      if (descendants.length > 0) {
        setDecline({ row, axis, descendants });
        return;
      }
    }

    await writeRules(applyCellEdit(rules, row, axis, level));
  };

  // Clearing a row removes its rule, so the row inherits again. Both cells clear
  // together, because a rule is one row.
  const clearRow = async (row: TreeRow) => {
    await writeRules(replaceRule(rules, row.path, null));
  };

  const changeSubfolders = async (row: TreeRow, includeSubfolders: boolean) => {
    if (row.rule === null) return;
    await writeRules(replaceRule(rules, row.path, { ...row.rule, includeSubfolders }));
  };

  // Adding a rule starts at the folder dialog. The rule it writes allows read-write
  // across what is under the folder, which the row can then narrow.
  const requestFolder = async (startPath: string) => {
    const choice = await picker.pick({ title: 'Add a path rule', startPath, includeSubfolders: true });
    if (choice === null) return;

    const rule: PathRule = {
      path: choice.path,
      includeSubfolders: choice.includeSubfolders,
      readType: 'Allow',
      writeType: 'Allow',
    };

    await writeRules(replaceRule(rules, choice.path, rule));
  };

  const resolveDecline = async (clearChildren: boolean) => {
    if (decline === null) return;

    const next = clearChildren
      ? removeRules(rules, decline.descendants.map((rule) => rule.path))
      : rules;

    setDecline(null);
    await writeRules(applyCellEdit(next, decline.row, decline.axis, 'Deny'));
  };

  const rows = flatten(tree, expanded);

  return (
    <>
      <CollapsibleSection title="File Access" count={rules.length} defaultOpen={false}>
        <AddCard label="Add rule" onClick={() => void requestFolder(rules[0]?.path ?? '')} />

        {rules.length === 0 && (
          <p className="project-section-empty">
            No rules. A stream reaches only the paths this project allows.
          </p>
        )}

        {rows.length > 0 && (
          <div className="fs-access">
            <div className="fs-access-head">
              <span className="fs-access-head-cell">read</span>
              <span className="fs-access-head-cell">write</span>
              <span className="fs-access-head-cell">sub</span>
              <span className="fs-access-head-cell fs-access-head-tree">tree</span>
            </div>

            {rows.map((row) => (
              <AccessRow
                key={row.path}
                row={row}
                expanded={expanded[row.path] === true}
                onToggle={() => void expand(row.path)}
                onCellChange={(axis, level) => void changeCell(row, axis, level)}
                onSubfoldersChange={(include) => void changeSubfolders(row, include)}
                onClear={() => void clearRow(row)}
              />
            ))}
          </div>
        )}
      </CollapsibleSection>

      {/* The in-browser picker, used only when this machine cannot present its own
          dialog. It sits outside the section so a folded section does not unmount
          the surface that is answering. */}
      <FileSystemPickerModal
        open={picker.fallbackOpen}
        onClose={picker.closeFallback}
        title="Choose a folder"
        initialIncludeSubfolders={picker.fallbackIncludeSubfolders}
        initialPath={picker.fallbackStartPath}
        onSelect={picker.resolveFallback}
      />

      {/* A stricter parent over more permissive children is a real change of what the
          project may reach, so the user says whether the children go with it. */}
      <Modal
        open={decline !== null}
        onClose={() => setDecline(null)}
        title="Deny under this folder"
        message={
          decline === null
            ? ''
            : `"${decline.row.path}" denies ${decline.axis} access, and ${decline.descendants.length} rule${
                decline.descendants.length === 1 ? '' : 's'
              } under it still allow it. Clear those rules so they inherit this denial?`
        }
        buttons={[
          { label: 'Keep them', onClick: () => void resolveDecline(false) },
          { label: 'Clear them', tone: 'danger', onClick: () => void resolveDecline(true) },
        ]}
      />
    </>
  );
}

// Flattens the tree into the rows a folded tree shows.
function flatten(rows: TreeRow[], expanded: Record<string, boolean>): TreeRow[] {
  const visible: TreeRow[] = [];

  const walk = (row: TreeRow) => {
    visible.push(row);
    if (expanded[row.path] === true) row.children.forEach(walk);
  };

  rows.forEach(walk);
  return visible;
}

interface AccessRowProps {
  row: TreeRow;
  expanded: boolean;
  onToggle: () => void;
  onCellChange: (axis: Axis, level: AccessLevel) => void;
  onSubfoldersChange: (include: boolean) => void;
  onClear: () => void;
}

// One row of the tree: what the path resolves to for reading and for writing,
// whether the rule covers what is under it, and the folder itself.
function AccessRow({
  row,
  expanded,
  onToggle,
  onCellChange,
  onSubfoldersChange,
  onClear,
}: AccessRowProps) {
  const hasRule = row.rule !== null;

  return (
    <div className="fs-access-row">
      <AccessCell
        axis="read"
        row={row}
        onChange={(level) => onCellChange('read', level)}
      />
      <AccessCell
        axis="write"
        row={row}
        onChange={(level) => onCellChange('write', level)}
      />

      <span className="fs-access-sub">
        {hasRule && (
          <input
            type="checkbox"
            checked={row.rule?.includeSubfolders ?? false}
            title="Apply this rule to everything under the path"
            onChange={(event) => onSubfoldersChange(event.target.checked)}
          />
        )}
      </span>

      <span className="fs-access-tree" style={{ paddingLeft: `${row.depth * 16}px` }}>
        {row.isDirectory ? (
          <button type="button" className="fs-access-chev" title="Open" onClick={onToggle}>
            {expanded ? <ChevronDown size={12} /> : <ChevronRight size={12} />}
          </button>
        ) : (
          <span className="fs-access-chev-spacer" />
        )}

        {row.isDirectory ? (
          expanded ? <FolderOpen size={13} className="fs-access-icon" /> : <Folder size={13} className="fs-access-icon" />
        ) : (
          <FileIcon size={13} className="fs-access-icon" />
        )}

        <span className={row.isDirectory ? 'fs-access-name fs-access-name--folder' : 'fs-access-name'}>
          {row.name}
        </span>

        {hasRule && (
          <button type="button" className="fs-access-clear" title="Clear this rule back to inherited" onClick={onClear}>
            <X size={11} />
          </button>
        )}
      </span>
    </div>
  );
}

interface AccessCellProps {
  axis: Axis;
  row: TreeRow;
  onChange: (level: AccessLevel) => void;
}

// One cell: the rule's own level when the row carries a rule, and the inherited
// level faded when it does not. Inherit is not an option in the list, because it is
// not a value the store holds.
function AccessCell({ axis, row, onChange }: AccessCellProps) {
  const own = row.rule === null ? null : cellOf(row.rule, axis);
  const effective = own ?? row.inherited[axis];
  const shown = effective ?? 'Deny';

  const source =
    own !== null
      ? 'this rule'
      : row.inherited.from === null
        ? 'no rule above it, so the path is refused'
        : `inherited from ${row.inherited.from}`;

  return (
    <span className="fs-access-cell">
      <select
        className={`fs-access-select fs-access-select--${shown.toLowerCase()}${own === null ? ' fs-access-select--inherited' : ''}`}
        value={own ?? ''}
        title={source}
        onChange={(event) => onChange(event.target.value as AccessLevel)}
      >
        {/* A row with no rule shows what it resolves to, but that value is not one
            of the three the control offers: the list holds only levels the store can
            hold, so choosing any of them writes a rule and the row stops inheriting. */}
        {own === null && (
          <option value="" disabled hidden>
            {shown}
          </option>
        )}
        {LEVELS.map((level) => (
          <option key={level.value} value={level.value}>
            {level.word}
          </option>
        ))}
      </select>
    </span>
  );
}
