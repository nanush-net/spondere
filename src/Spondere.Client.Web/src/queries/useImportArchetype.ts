import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ImportArchetypeResult } from "../types/entities";

// What the caller shows after an import. "issues" carries the created
// archetype so the user can open it and fix the flagged problems; "error" is a
// refusal, where nothing was created.
export interface ImportNotice {
  kind: "error" | "issues";
  message: string;
  openTarget: { id: string; name: string } | null;
}

// Shared import flow for the editor header and the catalog. The client process
// parses, validates and creates; the browser only reads the file and reports
// the outcome. onImported opens the created archetype's editor.
export function useImportArchetype(onImported: (archetypeId: string, name: string) => void) {
  const { entity } = useHubs();
  const queryClient = useQueryClient();
  const [notice, setNotice] = useState<ImportNotice | null>(null);

  const mutation = useMutation({
    mutationFn: async (file: File) =>
      entity.invoke<ImportArchetypeResult>("ImportArchetype", await file.text()),
  });

  const importFile = async (file: File) => {
    let result: ImportArchetypeResult;
    try {
      result = await mutation.mutateAsync(file);
    } catch {
      setNotice({
        kind: "error",
        message: "The client process could not import the file.",
        openTarget: null,
      });
      return;
    }

    if (result.status === "Rejected") {
      setNotice({
        kind: "error",
        message: result.reason ?? "The file is not a valid archetype.",
        openTarget: null,
      });
      return;
    }

    await queryClient.invalidateQueries({ queryKey: queryKeys.archetypes() });
    const id = result.archetypeId;
    if (id === null) {
      // The hub reported success without an id. Surfacing it beats ignoring it.
      setNotice({
        kind: "error",
        message: "The archetype was imported but its id did not come back. Reload the catalog to find it.",
        openTarget: null,
      });
      return;
    }
    const name = result.name ?? "Imported";

    if (result.status === "ImportedWithIssues") {
      const count = result.issues.length;
      setNotice({
        kind: "issues",
        message: `Archetype imported. It has ${count} validation ${count === 1 ? "issue" : "issues"}. Fix them in the editor.`,
        openTarget: { id, name },
      });
      return;
    }

    onImported(id, name);
  };

  const dismissNotice = () => setNotice(null);

  const openFromNotice = () => {
    if (notice?.openTarget) onImported(notice.openTarget.id, notice.openTarget.name);
    setNotice(null);
  };

  return { importFile, notice, dismissNotice, openFromNotice };
}
