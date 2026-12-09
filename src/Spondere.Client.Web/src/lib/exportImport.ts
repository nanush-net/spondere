import type { Archetype, ArchetypeNote, ConfigPageLayout, ControlTriggerBinding } from "../types/entities";
import type { ArchetypeGraph } from "../types/graph";
import { buildArchetype } from "./buildArchetype";

// Export/import reuse the Archetype wire type - the exact shape
// EntityHub.GetArchetype returns and UpdateArchetype accepts. No
// separate format, no separate serialization.

interface ExportableDocument {
  name: string;
  nodes: ArchetypeGraph["nodes"];
  edges: ArchetypeGraph["edges"];
  variables: ArchetypeGraph["variables"];
  layout: ConfigPageLayout;
  projections: string[];
  controlTriggerBindings: ControlTriggerBinding[];
  entryNodeId: string | null;
  notes: ArchetypeNote[];
}

// Serialize the editor document to Archetype-shaped JSON and trigger a download.
// The file carries the whole document, projections, bindings, and the entry node included, so an
// exported archetype re-imports as the same archetype. validationHash is empty -
// the receiving side revalidates. No hub call: the browser already holds the
// document.
export function exportArchetypeDocument(archetypeId: string, doc: ExportableDocument): void {
  const archetype = buildArchetype(archetypeId, { ...doc, lastValidatedHash: null });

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
// reject (repair is out of the validator).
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
