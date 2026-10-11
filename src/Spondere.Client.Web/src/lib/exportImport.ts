import type { Archetype, ArchetypeGraph, ConfigPageLayout } from "../types/wire";

// Export/import reuse the Archetype wire type - the exact shape
// RosterHub.GetArchetype returns and UpdateArchetype accepts (D-UI-044). No
// separate format, no separate serialization.

interface ExportableDocument {
  name: string;
  nodes: ArchetypeGraph["nodes"];
  edges: ArchetypeGraph["edges"];
  layout: ConfigPageLayout;
}

// Serialize the editor document to Archetype-shaped JSON and trigger a download.
// graphHash and validationHash are empty - the receiving side revalidates
// (D-GE-030). No hub call: the browser already holds the document.
export function exportArchetypeDocument(archetypeId: string, doc: ExportableDocument): void {
  const archetype: Archetype = {
    id: archetypeId,
    name: doc.name,
    graph: { nodes: doc.nodes, edges: doc.edges, graphHash: "" },
    layout: doc.layout,
    validationHash: "",
  };

  const blob = new Blob([JSON.stringify(archetype, null, 2)], { type: "application/json" });
  const url = URL.createObjectURL(blob);

  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = `${doc.name || "archetype"}.json`;
  anchor.click();

  URL.revokeObjectURL(url);
}

// Parse an imported archetype file. Corrupted JSON is rejected (null); a parsed
// object missing the graph shape is also rejected. Everything else is accepted
// and its validation issues surfaced by the caller - no auto-fix, no partial
// reject (D-GE-049 repair is out of the validator).
export function parseImportedArchetype(text: string): Archetype | null {
  let parsed: unknown;
  try {
    parsed = JSON.parse(text);
  } catch {
    return null;
  }

  if (!isArchetype(parsed)) return null;
  return parsed;
}

function isArchetype(value: unknown): value is Archetype {
  if (typeof value !== "object" || value === null) return false;
  const candidate = value as Partial<Archetype>;
  return (
    typeof candidate.id === "string" &&
    typeof candidate.graph === "object" &&
    candidate.graph !== null &&
    Array.isArray(candidate.graph.nodes) &&
    Array.isArray(candidate.graph.edges) &&
    typeof candidate.layout === "object" &&
    candidate.layout !== null
  );
}
