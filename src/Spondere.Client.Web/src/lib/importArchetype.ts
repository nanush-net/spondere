import type { HubConnection } from "@microsoft/signalr";
import { useEditorStore } from "../store/editorStore";
import { validateEditor } from "../queries/useValidateGraph";
import { parseImportedArchetype } from "./exportImport";
import type { Archetype } from "../types/entities";

export interface ImportedArchetype {
  archetypeId: string;
  name: string;
}

// Import an archetype from a JSON file: parse it, create the entity (the client
// process mints the id), seed its editor with the imported graph, then validate
// to surface issues - a pass auto-saves so the validation hash persists.
//
// One path, used by the editor header's import action and the catalog's, so the
// two never drift: an archetype imported from either place lands the same way.
// A parse failure (corrupted JSON, or a missing graph shape) opens nothing and
// returns null.
export async function importArchetypeFile(
  file: File,
  editor: HubConnection,
  createArchetype: (name: string) => Promise<Archetype>,
  saveArchetype: (archetypeId: string) => void,
): Promise<ImportedArchetype | null> {
  const parsed = parseImportedArchetype(await file.text());
  if (!parsed) return null;

  const name = parsed.name ?? "Imported";
  const created = await createArchetype(name);

  useEditorStore
    .getState()
    .openEditor(
      created.id,
      name,
      parsed.graph,
      parsed.layout,
      null,
      parsed.projections ?? null,
      parsed.controlTriggerBindings ?? null,
      parsed.entryNodeId ?? null,
      true,
      parsed.notes ?? null,
    );

  void validateEditor(editor, created.id).then((passed) => {
    if (passed) saveArchetype(created.id);
  });

  return { archetypeId: created.id, name };
}
