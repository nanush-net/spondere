import { useEffect, useRef, useState } from 'react';
import { ChevronDown, ChevronRight, ChevronsDownUp, ChevronsUpDown, File as FileIcon, Folder, FolderOpen, X } from 'lucide-react';
import { useQueryClient } from '@tanstack/react-query';
import { useHubs } from '../../connection/HubContext';
import { queryKeys } from '../../queries/keys';
import type { PathRule } from '../../types/entities';
import type { DirectoryListing } from '../../types/projects';
import { CollapsibleSection } from '../ui/CollapsibleSection';
import { Modal } from '../ui/Modal';
import { Tooltip } from '../ui/Tooltip';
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
  withSubfolders,
  revealChain,
  isStrictlyUnder,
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
// A cell showing an inherited value, or no value at all, renders faded; only a row's
// own entry reads at full strength.
//
// Every change goes back through the one write path. The browser never touches the
// policy file - it is a protected zone.
export function FileAccessSection({ projectId, rules }: FileAccessSectionProps) {
  const { policy: policyHub, filesystem: filesystemHub } = useHubs();
  const queryClient = useQueryClient();
  const picker = useFolderPicker();

  const [listings, setListings] = useState<Record<string, DirectoryListing>>({});
  const [expanded, setExpanded] = useState<Record<string, boolean>>({});
  const [decline, setDecline] = useState<DeclinePrompt | null>(null);
  const [highlight, setHighlight] = useState<string | null>(null);
  const highlightTimer = useRef<number | null>(null);

  const tree = buildTree(rules, listings);
  const rows = flatten(tree, expanded);

  useEffect(() => () => {
    if (highlightTimer.current !== null) window.clearTimeout(highlightTimer.current);
  }, []);

  const fetchListing = async (path: string): Promise<DirectoryListing | null> => {
    if (listings[path] !== undefined) return listings[path];

    try {
      const listing = await filesystemHub.invoke<DirectoryListing>('BrowseClientDirectory', path);
      setListings((current) => ({ ...current, [path]: listing }));
      return listing;
    } catch {
      // A folder that cannot be listed stays as the rule tree knows it. The tree is
      // still correct without the listing: it is the rules, not the disk.
      return null;
    }
  };

  const writeRules = async (next: PathRule[]) => {
    await policyHub.invoke('WritePathRules', projectId, next);
    await queryClient.invalidateQueries({ queryKey: queryKeys.pathRules(projectId) });
  };

  const expand = async (path: string) => {
    const opening = expanded[path] !== true;
    setExpanded((current) => ({ ...current, [path]: opening }));

    if (!opening) return;
    await fetchListing(path);
  };

  // Expanding to the rules means opening every folder that has a ruled path under
  // it, and nothing else. Folders without a rule below them stay folded, so the
  // reveal stays cheap no matter how large the browsed tree is.
  const setAllExpanded = (value: boolean) => {
    if (!value) {
      setExpanded({});
      return;
    }

    const rulePaths = rules.map((rule) => rule.path);
    const holdsRule = (path: string) => rulePaths.some((rulePath) => isStrictlyUnder(rulePath, path));

    const open: Record<string, boolean> = {};
    const walk = async (rows: TreeRow[]) => {
      for (const row of rows) {
        if (!row.isDirectory || !holdsRule(row.path)) continue;
        open[row.path] = true;
        const listing = await fetchListing(row.path);
        if (listing === null) continue;
        // The listing may reveal folders the rule tree does not know yet. They
        // become rows only after the state update, so recurse over a locally
        // built child view instead of the rendered tree.
        const childRows: TreeRow[] = listing.entries
          .filter((entry) => entry.isDirectory)
          .map((entry) => ({
            path: entry.fullPath,
            name: entry.name,
            depth: row.depth + 1,
            isDirectory: true,
            rule: null,
            children: [],
            listed: true,
            inherited: { read: null, write: null, from: null },
            ancestors: [],
          }));
        await walk(childRows);
      }
    };

    void walk(tree).then(() => setExpanded({ ...open }));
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
    await writeRules(withSubfolders(rules, row, includeSubfolders));
  };

  // Flash a row so the user can see where an add landed.
  const flashRow = (path: string) => {
    if (highlightTimer.current !== null) window.clearTimeout(highlightTimer.current);
    setHighlight(path);
    highlightTimer.current = window.setTimeout(() => setHighlight(null), 1600);
  };

  // Adding a root path writes a rule at the picked folder, unfolds the chain from
  // the nearest rule down to it, and flashes the row it created. A path above an
  // existing rule becomes the new branch root; a path inside one is revealed in place.
  const requestRootPath = async () => {
    const choice = await picker.pick({ title: 'Add a root path', startPath: rules[0]?.path ?? '', includeSubfolders: true });
    if (choice === null) return;

    const rule: PathRule = {
      path: choice.path,
      includeSubfolders: choice.includeSubfolders,
      readType: 'Allow',
      writeType: 'Allow',
    };

    // The new rule is in the list from here on, so the reveal chain starts at the
    // nearest rule above the path, or at the path itself when it opens a new branch.
    const nextRules = replaceRule(rules, choice.path, rule);
    await writeRules(nextRules);

    // Unfold from that rule down so the row is on screen, then the row itself so
    // its children are listed. Nothing above the rule is opened.
    const opening: Record<string, boolean> = {};
    for (const ancestor of revealChain(nextRules, choice.path)) opening[ancestor] = true;
    setExpanded((current) => ({ ...current, ...opening }));
    for (const ancestor of Object.keys(opening)) await fetchListing(ancestor);

    flashRow(choice.path);
  };

  const resolveDecline = async (clearChildren: boolean) => {
    if (decline === null) return;

    const next = clearChildren
      ? removeRules(rules, decline.descendants.map((rule) => rule.path))
      : rules;

    setDecline(null);
    await writeRules(applyCellEdit(next, decline.row, decline.axis, 'Deny'));
  };

  return (
    <>
      <CollapsibleSection title="File Access" count={rules.length} defaultOpen={false}>
        <div className="fs-access-toolbar">
          <AddCard label="Add Root Path" onClick={() => void requestRootPath()} />
          <div className="fs-access-toolbar-actions">
            <Tooltip content="Expand the folders that hold ruled paths">
              <button type="button" className="fs-access-tool" onClick={() => setAllExpanded(true)}>
                <ChevronsUpDown size={13} />
                <span>Expand all</span>
              </button>
            </Tooltip>
            <Tooltip content="Collapse every folder in the tree">
              <button type="button" className="fs-access-tool" onClick={() => setAllExpanded(false)}>
                <ChevronsDownUp size={13} />
                <span>Collapse all</span>
              </button>
            </Tooltip>
          </div>
        </div>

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
              <span className="fs-access-head-cell fs-access-head-clr">clr</span>
              <span className="fs-access-head-cell fs-access-head-sub">sub</span>
              <span className="fs-access-head-cell fs-access-head-tree">tree</span>
            </div>

            {rows.map((row, index) => (
              <AccessRow
                key={row.path}
                row={row}
                striped={index % 2 === 1}
                highlighted={highlight === row.path}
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
  striped: boolean;
  highlighted: boolean;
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
  striped,
  highlighted,
  expanded,
  onToggle,
  onCellChange,
  onSubfoldersChange,
  onClear,
}: AccessRowProps) {
  const hasRule = row.rule !== null;
  const rowClass = [
    'fs-access-row',
    striped ? 'fs-access-row--striped' : '',
    highlighted ? 'fs-access-row--highlight' : '',
  ]
    .filter(Boolean)
    .join(' ');

  return (
    <div className={rowClass}>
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

      <span className="fs-access-clr">
        <Tooltip content={hasRule ? 'Clear this rule back to inherited' : 'No rule to clear'}>
          <button
            type="button"
            className={`fs-access-clear${hasRule ? '' : ' fs-access-clear--off'}`}
            disabled={!hasRule}
            onClick={onClear}
          >
            <X size={11} />
          </button>
        </Tooltip>
      </span>

      <span className="fs-access-sub">
        {row.isDirectory && (
          <Tooltip content="Apply this rule to everything under the path">
            <input
              type="checkbox"
              checked={row.rule?.includeSubfolders ?? false}
              onChange={(event) => onSubfoldersChange(event.target.checked)}
            />
          </Tooltip>
        )}
      </span>

      <span className="fs-access-tree" style={{ paddingLeft: `${row.depth * 16}px` }}>
        {row.isDirectory ? (
          <Tooltip content={expanded ? 'Collapse' : 'Expand'}>
            <button type="button" className="fs-access-toggle" onClick={onToggle}>
              {expanded ? <ChevronDown size={12} className="fs-access-toggle-chev" /> : <ChevronRight size={12} className="fs-access-toggle-chev" />}
              {expanded ? (
                <FolderOpen size={13} className="fs-access-icon fs-access-icon--folder" />
              ) : (
                <Folder size={13} className="fs-access-icon fs-access-icon--folder" />
              )}
            </button>
          </Tooltip>
        ) : (
          <>
            <span className="fs-access-chev-spacer" />
            <FileIcon size={13} className="fs-access-icon fs-access-icon--file" />
          </>
        )}

        <span className={row.isDirectory ? 'fs-access-name fs-access-name--folder' : 'fs-access-name'}>
          {row.name}
        </span>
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
  const unassigned = effective === null;

  const source =
    own !== null
      ? 'this rule'
      : row.inherited.from === null
        ? 'no rule above it, so the path is refused'
        : `inherited from ${row.inherited.from}`;

  const stateClass = unassigned
    ? 'fs-access-select--unassigned'
    : `fs-access-select--${shown.toLowerCase()}`;

  return (
    <span className="fs-access-cell">
      <Tooltip content={source} side="top">
        <select
          className={`fs-access-select ${stateClass}${own === null ? ' fs-access-select--inherited' : ''}`}
          value={own ?? ''}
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
      </Tooltip>
    </span>
  );
}
