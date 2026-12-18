import { useMutation } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { archetypeFileName, downloadTextFile } from "../lib/downloadTextFile";
import type { ExportArchetypeResult } from "../types/entities";

// Export is the client process's to produce: the browser asks EntityHub for
// the archetype in the storage format and downloads what it gets back. The
// stored version is exported, never the unsaved editor document.
export function useExportArchetype() {
  const { entity } = useHubs();

  return useMutation({
    mutationFn: async (archetypeId: string) => {
      const result = await entity.invoke<ExportArchetypeResult | null>("ExportArchetype", archetypeId);
      if (!result) throw new Error("The archetype no longer exists.");
      downloadTextFile(archetypeFileName(result.name), result.json);
    },
  });
}
