import { useCallback, useEffect, useRef } from "react";
import { useHubs } from "../connection/HubContext";
import { useEditorStore } from "../store/editorStore";
import { useValidationStore } from "../store/validationStore";
import { edgeKey } from "../lib/graphTranslate";
import type { ValidationIssueDto } from "../types/wire";

// Real-time checks (D-GE-029): fire one named check over SignalR, merge the
// result into the validation store on resolve. Non-blocking - the UI never
// waits. The check names are the engine's granular check ids.
export type CheckName =
  | "node-type-registered"
  | "edge-node-exists"
  | "edge-port-exists"
  | "edge-type-match";

// The check-firing primitive: run one check against the editor's current graph.
// Errors are swallowed - a dropped real-time check is not a blocking failure,
// the full Validate button remains the authoritative path.
export function useRunCheck(editorKey: string) {
  const { roster } = useHubs();

  return useCallback(
    async (check: CheckName): Promise<void> => {
      const doc = useEditorStore.getState().editors[editorKey];
      if (!doc) return;

      try {
        const issue = await roster.invoke<ValidationIssueDto | null>("RunCheck", check, {
          nodes: doc.nodes,
          edges: doc.edges,
          graphHash: "",
        });
        useValidationStore.getState().mergeCheck(editorKey, check, issue);
      } catch {
        // Real-time check dropped; the badge and full validation are unaffected.
      }
    },
    [roster, editorKey],
  );
}

// The one place real-time checks are wired: watch the editor document and react
// to structural changes. A node added fires node-type-registered; an edge added
// fires the three edge checks; any removal prunes the issues anchored to the
// gone elements. Moves, renames, and config edits change no id, so they fire
// nothing. Keeping the wiring here (not at each mutation call site) means the
// check policy lives in one file.
export function useEditorChecks(editorKey: string) {
  const runCheck = useRunCheck(editorKey);
  const nodes = useEditorStore((s) => s.editors[editorKey]?.nodes);
  const edges = useEditorStore((s) => s.editors[editorKey]?.edges);
  const prevRef = useRef<{ nodeIds: Set<string>; edgeKeys: Set<string> } | null>(null);

  useEffect(() => {
    const nodeList = nodes ?? [];
    const edgeList = edges ?? [];

    const current = {
      nodeIds: new Set(nodeList.map((n) => n.nodeId)),
      edgeKeys: new Set(edgeList.map((e) => edgeKey(e))),
    };
    const prev = prevRef.current;
    prevRef.current = current;

    // First observation (seed from the fetched archetype): no checks run until
    // the author edits.
    if (!prev) return;

    const addedNode = [...current.nodeIds].some((id) => !prev.nodeIds.has(id));
    const addedEdge = [...current.edgeKeys].some((key) => !prev.edgeKeys.has(key));
    const removed =
      [...prev.nodeIds].some((id) => !current.nodeIds.has(id)) ||
      [...prev.edgeKeys].some((key) => !current.edgeKeys.has(key));

    if (removed) {
      useValidationStore.getState().pruneToGraph(editorKey, nodeList, edgeList);
    }
    if (addedNode) {
      void runCheck("node-type-registered");
    }
    if (addedEdge) {
      void runCheck("edge-node-exists");
      void runCheck("edge-port-exists");
      void runCheck("edge-type-match");
    }
  }, [nodes, edges, editorKey, runCheck]);
}
