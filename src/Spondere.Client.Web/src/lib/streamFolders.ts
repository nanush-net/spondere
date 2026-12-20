import type { EventStream } from "../types/entities";

// Shared folder-name validation: trimmed, 1-64 chars, not a case-insensitive
// duplicate of another registry entry. `allow` is the entry being renamed,
// exempt from the duplicate check.
export function validateFolderName(name: string, registry: string[], allow?: string): string | null {
  if (name.length > 64) return "Folder names are limited to 64 characters.";
  const dup = registry.some(
    (entry) =>
      entry.toLowerCase() === name.toLowerCase() &&
      entry.toLowerCase() !== allow?.toLowerCase(),
  );
  if (dup) return "A folder with that name already exists.";
  return null;
}

export interface StreamFolderGroup {
  folder: string;
  streams: EventStream[];
}

export interface GroupedStreams {
  // Filed nowhere; renders without a group header, in input order.
  unfiled: EventStream[];
  // One entry per folder that has members, ordered by the position of each
  // group's first member in the input order; then one entry per registry
  // folder with no members, in registry order, so "New folder" has a visible
  // result before any stream is filed under it.
  groups: StreamFolderGroup[];
}

// Groups pre-sorted streams by folder. Streams arrive already ordered by the
// caller (the roster sort); this only partitions - it never re-orders streams
// inside a group or the unfiled run, and it derives group order from member
// order. A stream whose folder is not in the registry still gets its group -
// the roster shows what is on disk rather than hiding it.
export function groupStreamsByFolder(
  streams: EventStream[],
  registry: string[],
): GroupedStreams {
  const unfiled: EventStream[] = [];
  const membersByFolder = new Map<string, EventStream[]>();

  for (const stream of streams) {
    const folder = stream.folder;
    if (folder === null) {
      unfiled.push(stream);
      continue;
    }
    const members = membersByFolder.get(folder);
    if (members) members.push(stream);
    else membersByFolder.set(folder, [stream]);
  }

  const groups: StreamFolderGroup[] = [];
  const seen = new Set<string>();

  // Groups with members, ordered by first member's input position.
  for (const stream of streams) {
    const folder = stream.folder;
    if (folder === null || seen.has(folder)) continue;
    seen.add(folder);
    groups.push({ folder, streams: membersByFolder.get(folder)! });
  }

  // Registry folders with no members trail, in registry order.
  for (const folder of registry) {
    if (seen.has(folder)) continue;
    seen.add(folder);
    groups.push({ folder, streams: [] });
  }

  // A folder a stream carries that the registry lost (deleted concurrently in
  // another browser) still renders, last, so the streams are not hidden.
  for (const [folder, members] of membersByFolder) {
    if (seen.has(folder)) continue;
    groups.push({ folder, streams: members });
  }

  return { unfiled, groups };
}
