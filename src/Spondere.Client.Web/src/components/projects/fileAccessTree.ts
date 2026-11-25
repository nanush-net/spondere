import type { PathRule } from "../../types/entities";
import type { DirectoryListing } from "../../types/projects";

// The three levels a rule cell can carry. Inherit is not a level and not a stored
// value: a row with no rule inherits, and inheritance is rendered, never written.
export type AccessLevel = "Deny" | "Hitl" | "Allow";

// The level order the authoring clamps compare. A row's write cell never outranks
// its read cell, and the clamps keep it that way while the user edits.
export const LEVEL_ORDER: Record<AccessLevel, number> = { Deny: 0, Hitl: 1, Allow: 2 };

// The levels in the order the control offers them: strictest first.
export const LEVELS: { value: AccessLevel; word: string }[] = [
  { value: "Deny", word: "Deny" },
  { value: "Hitl", word: "HITL" },
  { value: "Allow", word: "Allow" },
];

// The axis a cell belongs to. A read covers the read actions; a write covers write
// and delete.
export type Axis = "read" | "write";

// What a row's cells resolve to when the row carries no entry of its own.
export interface InheritedCells {
  read: AccessLevel | null;
  write: AccessLevel | null;
  // The row the cells are inherited from, or null when nothing governs the row.
  from: string | null;
}

// One row of the tree. A row carries a rule when the project has one for its path;
// a row without one is a place the user can still write a rule.
export interface TreeRow {
  path: string;
  name: string;
  depth: number;
  isDirectory: boolean;
  rule: PathRule | null;
  children: TreeRow[];
  // Whether the browser listing for this row has been merged in.
  listed: boolean;
  inherited: InheritedCells;
  // The rows from the top of the tree down to this row's parent, nearest last.
  ancestors: TreeRow[];
}

// A change the user asked for that a more permissive descendant makes ambiguous:
// the parent's cell becomes Deny while rules under it still permit the axis.
export interface DeclinePrompt {
  row: TreeRow;
  axis: Axis;
  // The rules under the row that permit the axis more than the new cell does.
  descendants: PathRule[];
}

// Reads a rule's cell for one axis.
export function cellOf(rule: PathRule, axis: Axis): AccessLevel {
  return axis === "read" ? rule.readType : rule.writeType;
}

// Reads a rule with one axis's cell replaced.
function withCell(rule: PathRule, axis: Axis, level: AccessLevel): PathRule {
  return axis === "read"
    ? { ...rule, readType: level }
    : { ...rule, writeType: level };
}

// Builds the tree from the project's rules and the directories browsed so far.
//
// The top of the tree is the shallowest rule path of each branch: a rule whose path
// has no rule above it is a root, and every deeper rule hangs from the nearest rule
// above it. A folder between two rules appears as a row without a rule, so the
// hierarchy reads even when only the ends of it are governed.
export function buildTree(
  rules: PathRule[],
  listings: Record<string, DirectoryListing>,
): TreeRow[] {
  const ruleByPath = new Map<string, PathRule>();
  for (const rule of rules) ruleByPath.set(rule.path, rule);

  const nodePaths = new Set<string>();
  for (const rule of rules) {
    for (const path of chainToRoot(rule.path, ruleByPath)) nodePaths.add(path);
  }

  // A listing states which of its entries are folders, so a listed file never
  // renders as a folder. An unlisted path is a folder when something hangs under it.
  const directories = new Set<string>();
  for (const listing of Object.values(listings)) {
    nodePaths.add(listing.path);
    directories.add(listing.path);
    for (const entry of listing.entries) {
      nodePaths.add(entry.fullPath);
      if (entry.isDirectory) directories.add(entry.fullPath);
    }
  }

  const rowsByPath = new Map<string, TreeRow>();
  for (const path of [...nodePaths].sort(byDepth)) {
    // A path with a rule is treated as a folder even before its listing is known:
    // rules come from the folder picker, so the row must be expandable to reach
    // what is under it.
    const isDirectory = directories.has(path) || hasChild(nodePaths, path) || ruleByPath.has(path);
    rowsByPath.set(path, {
      path,
      name: nameOf(path),
      depth: 0,
      isDirectory,
      rule: ruleByPath.get(path) ?? null,
      children: [],
      listed: listings[path] !== undefined,
      inherited: { read: null, write: null, from: null },
      ancestors: [],
    });
  }

  const roots: TreeRow[] = [];
  for (const [path, row] of rowsByPath) {
    const parent = rowsByPath.get(parentOf(path) ?? "");
    if (parent === undefined) {
      roots.push(row);
      continue;
    }
    parent.children.push(row);
  }

  // Folders first, then files, alphabetical within each group.
  const order = (left: TreeRow, right: TreeRow) => {
    if (left.isDirectory !== right.isDirectory) return left.isDirectory ? -1 : 1;
    return left.name.localeCompare(right.name);
  };
  const settle = (rows: TreeRow[], ancestors: TreeRow[], inherited: InheritedCells) => {
    rows.sort(order);
    for (const row of rows) {
      row.depth = ancestors.length;
      row.ancestors = ancestors;
      row.inherited = inherited;
      // A row that covers its subtree passes its own cells down; a row that does not
      // passes whatever it was handed.
      const passed: InheritedCells = row.rule?.includeSubfolders === true
        ? { read: row.rule.readType, write: row.rule.writeType, from: row.path }
        : inherited;
      settle(row.children, [...ancestors, row], passed);
    }
  };
  settle(roots, [], { read: null, write: null, from: null });

  return roots;
}

// Finds the rules under a row that permit an axis more than a cell would.
export function morePermissiveDescendants(
  rules: PathRule[],
  row: TreeRow,
  axis: Axis,
  level: AccessLevel,
): PathRule[] {
  return rules.filter(
    (rule) =>
      isStrictlyUnder(rule.path, row.path) &&
      LEVEL_ORDER[cellOf(rule, axis)] > LEVEL_ORDER[level],
  );
}

// Applies one cell edit to the rule set, with the row invariants.
//
// A row with no entry materializes from what it inherits, so the first edit commits
// both cells rather than leaving one unset. A write above the read pulls the read up;
// a read below the write pulls the write down. A read edit also pulls the nearest
// holding ancestor up to it, so the route grants what the row requires.
export function applyCellEdit(
  rules: PathRule[],
  row: TreeRow,
  axis: Axis,
  level: AccessLevel,
): PathRule[] {
  const next = new Map<string, PathRule>();
  for (const rule of rules) next.set(rule.path, rule);

  const entry: PathRule = row.rule ?? {
    path: row.path,
    includeSubfolders: false,
    readType: row.inherited.read ?? "Deny",
    writeType: row.inherited.write ?? "Deny",
  };

  let edited = withCell(entry, axis, level);

  if (axis === "write" && LEVEL_ORDER[edited.readType] < LEVEL_ORDER[edited.writeType]) {
    edited = { ...edited, readType: edited.writeType };
  }

  if (axis === "read" && LEVEL_ORDER[edited.writeType] > LEVEL_ORDER[edited.readType]) {
    edited = { ...edited, writeType: edited.readType };
  }

  next.set(edited.path, edited);

  if (axis === "read") {
    for (const ancestor of pullReadAncestors(row, edited.readType)) {
      next.set(ancestor.path, ancestor);
    }
  }

  return [...next.values()];
}

// Raises the ancestors a read edit needs raised, so the row's read is granted along
// its route. The nearest ancestor that holds a subtree is the one edited; with no
// holder on the route, every ancestor that carries a read below the new level rises.
function pullReadAncestors(row: TreeRow, level: AccessLevel): PathRule[] {
  const raised: PathRule[] = [];

  for (let index = row.ancestors.length - 1; index >= 0; index--) {
    const holder = row.ancestors[index].rule;
    if (holder === null || !holder.includeSubfolders) continue;

    if (LEVEL_ORDER[holder.readType] < LEVEL_ORDER[level]) {
      raised.push({ ...holder, readType: level });
    }

    return raised;
  }

  for (const ancestor of row.ancestors) {
    if (ancestor.rule === null) continue;
    if (LEVEL_ORDER[ancestor.rule.readType] >= LEVEL_ORDER[level]) continue;
    raised.push({ ...ancestor.rule, readType: level });
  }

  return raised;
}

// Sets the subtree flag on a row's rule. A row without a rule gets one materialized
// from what it inherits, the same first-touch rule the cell edits follow.
export function withSubfolders(
  rules: PathRule[],
  row: TreeRow,
  includeSubfolders: boolean,
): PathRule[] {
  const base: PathRule = row.rule ?? {
    path: row.path,
    includeSubfolders,
    readType: row.inherited.read ?? "Deny",
    writeType: row.inherited.write ?? "Deny",
  };
  return replaceRule(rules, row.path, { ...base, includeSubfolders });
}

// The chain of ancestor paths from the root down to the path itself. Used to
// unfold the rows a newly added path sits under.
export function ancestorPaths(path: string): string[] {
  const chain: string[] = [];
  let current: string | null = withoutTrailingSeparator(path);

  while (current !== null) {
    chain.unshift(current);
    const parent: string | null = parentOf(current);
    if (parent === current) break;
    current = parent;
  }

  return chain;
}

// The rows to open so a newly added path is on screen with its contents listed.
//
// A path with no rule above it is a root of its branch, so only the path itself
// opens. A path under an existing rule opens the chain from that rule down, so
// the new row is visible without unfolding anything above the rule.
export function revealChain(rules: PathRule[], path: string): string[] {
  const rulePaths = new Set(rules.map((rule) => rule.path));
  const chain = ancestorPaths(path);

  for (let index = chain.length - 2; index >= 0; index--) {
    if (rulePaths.has(chain[index])) return chain.slice(index);
  }

  return [path];
}

// Replaces a row's rule, or removes it when the replacement is null.
export function replaceRule(rules: PathRule[], path: string, rule: PathRule | null): PathRule[] {
  const without = rules.filter((candidate) => candidate.path !== path);
  return rule === null ? without : [...without, rule];
}

// Removes the named rules from the set.
export function removeRules(rules: PathRule[], paths: string[]): PathRule[] {
  const removed = new Set(paths);
  return rules.filter((rule) => !removed.has(rule.path));
}

// The chain of rule paths from the nearest rule above a path down to the path itself.
//
// A rule with no rule above it is the top of its branch, so its chain is the path
// alone: the tree never reaches past the shallowest rule a project states. Folders
// between two rules come from the browsed listings, not from this chain.
function chainToRoot(path: string, ruleByPath: Map<string, PathRule>): string[] {
  const chain = [path];
  let current = path;

  for (;;) {
    const parent = parentOf(current);
    if (parent === null || parent === current) return chain;
    if (ruleByPath.has(parent)) {
      chain.push(parent);
      return chain.reverse();
    }
    current = parent;
  }
}

// The separators a path may carry. The client process reports paths in its own
// platform's form, so both forms are read here and neither is rewritten.
const SEPARATORS = ["/", "\\"];

// Reads a path without its trailing separator, except at a root.
function withoutTrailingSeparator(path: string): string {
  if (path.length <= 1) return path;
  return SEPARATORS.includes(path[path.length - 1]) ? path.slice(0, -1) : path;
}

// Reads a path's parent, or null at a filesystem root.
function parentOf(path: string): string | null {
  const trimmed = withoutTrailingSeparator(path);
  const separator = lastSeparatorIndex(trimmed);
  if (separator < 0) return null;
  // A filesystem root has no parent, including "/" and "C:\" themselves.
  if (separator === 0) return trimmed.length === 1 ? null : trimmed.slice(0, 1);
  // A Windows drive root keeps its separator, so "C:\" is a root and not "C:".
  if (separator === 2 && /^[A-Za-z]:[\\/]/.test(trimmed)) return trimmed.length === 3 ? null : trimmed.slice(0, 3);
  return trimmed.slice(0, separator);
}

// Reads a path's last segment.
function nameOf(path: string): string {
  const trimmed = withoutTrailingSeparator(path);
  const separator = lastSeparatorIndex(trimmed);
  return separator < 0 ? trimmed : trimmed.slice(separator + 1);
}

// Reports whether one path sits strictly under another.
export function isStrictlyUnder(path: string, ancestor: string): boolean {
  const prefix = withTrailingSeparator(ancestor);
  return path.length > prefix.length && path.startsWith(prefix);
}

// Reports whether any path in the set is a child of the given path.
function hasChild(paths: Set<string>, path: string): boolean {
  const prefix = withTrailingSeparator(path);
  for (const candidate of paths) {
    if (candidate.length > prefix.length && candidate.startsWith(prefix)) return true;
  }
  return false;
}

// Orders paths shallowest first, so a parent is built before its children.
function byDepth(left: string, right: string): number {
  const depth = (path: string) => path.split(/[\\/]/).filter(Boolean).length;
  const difference = depth(left) - depth(right);
  return difference !== 0 ? difference : left.localeCompare(right);
}

// Reads a path with exactly one trailing separator.
function withTrailingSeparator(path: string): string {
  return SEPARATORS.includes(path[path.length - 1]) ? path : `${path}/`;
}

// Reads the index of a path's last separator, or -1 when it has none.
function lastSeparatorIndex(path: string): number {
  for (let index = path.length - 1; index >= 0; index--) {
    if (SEPARATORS.includes(path[index])) return index;
  }
  return -1;
}
