// Structural equality for config values. Replaces JSON.stringify comparisons
// that are order-sensitive and fail for undefined. Config values are
// primitives, plain objects, or arrays - no functions, no cycles.
export function valueEquals(a: unknown, b: unknown): boolean {
  if (a === b) return true;
  if (a === null || b === null) return false;
  if (typeof a !== typeof b) return false;
  if (typeof a !== "object") return false;

  const aObj = a as Record<string, unknown>;
  const bObj = b as Record<string, unknown>;
  const aKeys = Object.keys(aObj);
  const bKeys = Object.keys(bObj);
  if (aKeys.length !== bKeys.length) return false;

  return aKeys.every(
    (key) => bKeys.includes(key) && valueEquals(aObj[key], bObj[key]),
  );
}
