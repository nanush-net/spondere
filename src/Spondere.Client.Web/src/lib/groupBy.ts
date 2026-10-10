// Group items by a key function. Returns a Map of key -> items. Items whose key
// is null or undefined are skipped - a missing key is not a group.
export function groupBy<T, K extends string>(
  items: T[],
  keyOf: (item: T) => K | null | undefined,
): Map<K, T[]> {
  const groups = new Map<K, T[]>();
  for (const item of items) {
    const key = keyOf(item);
    if (key === null || key === undefined) continue;
    const group = groups.get(key);
    if (group) {
      group.push(item);
    } else {
      groups.set(key, [item]);
    }
  }
  return groups;
}
