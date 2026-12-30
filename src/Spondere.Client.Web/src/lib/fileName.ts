// The file name shown for a path, as the trailing path segment. Display only -
// paths are never reconstructed from it.
export function fileName(path: string): string {
  const segments = path.split(/[\\/]/);
  return segments[segments.length - 1] || path;
}
