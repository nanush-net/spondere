import type { TypeDefinitionDto } from "../types/config";

// Whether a type resolves only through a pool. A pool-only value is a
// reference to a pool entry, and the reference is completed by pool validation,
// so it is profile data: a graph value would carry an unvalidated reference.
export function isPoolOnly(typeDefinition: TypeDefinitionDto | null): boolean {
  if (!typeDefinition) return false;
  return typeDefinition.supportsPool && !typeDefinition.supportsEmbedded;
}

// Whether the graph author decides this type's surfacing. A pool-only type
// always surfaces, so the author has no choice; a type with neither value kind
// never surfaces, and a graph-only type is out of every profile's reach, so the
// author has none either. A type that is both pool and embedded is the author's
// choice: surface it, or pin a fixed embedded value on the graph.
export function isAuthorSurfaced(typeDefinition: TypeDefinitionDto | null): boolean {
  if (!typeDefinition) return false;
  return typeDefinition.supportsEmbedded && !typeDefinition.isGraphOnly;
}
