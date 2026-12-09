import { useEffect } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import { toControlTriggerBindings, useEditorStore } from "../store/editorStore";
import type { DraftEntryDto, DraftPayloadDto } from "../types/editor";

// Debounce window for the draft autosave (~5-10s). The browser owns
// the timing; the client process just receives and writes.
const DRAFT_DEBOUNCE_MS = 5000;

// Mutation: EditorHub.SaveCrashDraft. Persists the editor document as the
// archetype's crash draft. No cache invalidation - the draft list is read at
// launch, not live.
export function useSaveDraft() {
  const { editor } = useHubs();

  return useMutation({
    mutationFn: async (payload: DraftPayloadDto) => {
      await editor.invoke("SaveCrashDraft", payload);
    },
  });
}

// Query: EditorHub.ListCrashDrafts. The recovery prompt reads this at launch.
export function useCrashDrafts(enabled: boolean) {
  const { editor } = useHubs();

  return useQuery<DraftEntryDto[]>({
    queryKey: queryKeys.crashDrafts(),
    queryFn: async () => await editor.invoke<DraftEntryDto[]>("ListCrashDrafts"),
    enabled,
  });
}

// Mutation: EditorHub.DeleteCrashDraft. Discard a draft (recovery prompt).
export function useDeleteDraft() {
  const { editor } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (archetypeId: string) => {
      await editor.invoke("DeleteCrashDraft", archetypeId);
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.crashDrafts() });
    },
  });
}

// Fetch a single draft's payload for recovery (EditorHub.LoadCrashDraft).
export function useLoadDraft() {
  const { editor } = useHubs();

  return useMutation({
    mutationFn: async (archetypeId: string) =>
      await editor.invoke<DraftPayloadDto | null>("LoadCrashDraft", archetypeId),
  });
}

// The draft autosave: while the editor is dirty, a debounced timer writes the
// document as the archetype's draft. The document reference changes on every
// mutation, so the effect re-runs and the timer resets on each edit - one write
// after the author pauses. Cleanup clears the timer on unmount (tab close) and
// on the isDirty transition (save clears it). Mounted by the viewport.
export function useDraftAutosave(editorKey: string): void {
  const doc = useEditorStore((s) => s.editors[editorKey]);
  const { mutate } = useSaveDraft();

  const isDirty = doc?.isDirty ?? false;

  useEffect(() => {
    if (!doc || !isDirty) return;

    const timer = setTimeout(() => {
      mutate({
        archetypeId: editorKey,
        name: doc.name,
        graph: { nodes: doc.nodes, edges: doc.edges, graphHash: "", variables: doc.variables },
        layout: doc.layout,
        lastValidatedHash: doc.lastValidatedHash,
        projections: doc.projections,
        controlTriggerBindings: toControlTriggerBindings(doc.controlTriggerBindings),
        entryNodeId: doc.entryNodeId,
        notes: doc.notes,
      });
    }, DRAFT_DEBOUNCE_MS);

    return () => clearTimeout(timer);
  }, [doc, editorKey, isDirty, mutate]);
}
