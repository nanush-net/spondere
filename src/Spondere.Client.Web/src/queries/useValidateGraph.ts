import { useMutation } from "@tanstack/react-query";
import type { HubConnection } from "@microsoft/signalr";
import { useHubs } from "../connection/HubContext";
import { useEditorStore } from "../store/editorStore";
import { useValidationStore } from "../store/validationStore";
import { useSaveArchetype } from "./useSaveArchetype";
import { buildArchetype } from "../lib/buildArchetype";
import type { ValidationResultDto } from "../types/editor";

// Run full validation on an editor's current graph and apply the result: the
// issue set replaces the validation store's, and a pass stamps the validated
// hash (badge appears). Returns whether it passed - the caller auto-saves on a
// pass (a successful validation saves, so the hash persists).
// Shared by the Validate button and the import path.
//
// The archetype is validated whole, not as a bare graph: its projections and
// control trigger bindings take part in validation and in the hash. buildArchetype
// reads all of them from the editing document.
export async function validateEditor(
  editor: HubConnection,
  editorKey: string,
): Promise<boolean> {
  const doc = useEditorStore.getState().editors[editorKey];
  if (!doc) return false;

  const archetype = buildArchetype(editorKey, doc);

  const result = await editor.invoke<ValidationResultDto>("ValidateGraph", archetype);

  useValidationStore.getState().setFullResult(editorKey, result);
  if (result.passed) {
    useEditorStore.getState().markValidated(editorKey, result.hash);
  }
  return result.passed;
}

// Mutation: EditorHub.ValidateGraph (the Validate button). The graph is a
// snapshot at call time - edits during the call clear the hash anyway. On a
// pass the archetype is auto-saved so the validation hash persists - the
// save reads the hash markValidated just stamped.
export function useValidateGraph(editorKey: string) {
  const { editor } = useHubs();
  const saveArchetype = useSaveArchetype();

  return useMutation({
    mutationFn: () => validateEditor(editor, editorKey),
    onSuccess: (passed) => {
      if (passed) saveArchetype.mutate(editorKey);
    },
  });
}
