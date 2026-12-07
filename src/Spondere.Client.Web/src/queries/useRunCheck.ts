import { useCallback, useEffect, useRef } from "react";
import { useHubs } from "../connection/HubContext";
import { useEditorStore } from "../store/editorStore";
import { useValidationStore } from "../store/validationStore";
import { edgeKey } from "../lib/graphTranslate";
import { buildArchetype } from "../lib/buildArchetype";
import type { ValidationIssueDto } from "../types/editor";

// Real-time checks: fire one named check over SignalR, replace that check's
// slice of the validation store on resolve. Non-blocking - the UI never waits.
// The check names are the engine's granular check ids.
export type CheckName =
  | "node-type-registered"
  | "edge-node-exists"
  | "edge-port-exists"
  | "edge-type-match"
  | "control-binding-control-id-unique"
  | "control-binding-node-exists"
  | "control-binding-payload-type"
  | "control-binding-node-unique"
  | "variable-default-required";

// The checks a binding edit fires. The binding checks are set-level, so one
// control edit can change the answer for another; all four run together.
const BINDING_CHECKS: CheckName[] = [
  "control-binding-control-id-unique",
  "control-binding-node-exists",
  "control-binding-payload-type",
  "control-binding-node-unique",
];

// The check-firing primitive: run one check against the editor's current
// archetype. The archetype is sent whole, because the binding checks read its
// projections and bindings. The check answers with every issue it found; an
// empty list means it passed. The store replaces that check's whole slice, so a
// stale flag from an earlier fire dies with it. Errors are swallowed - a dropped
// real-time check is not a blocking failure, the full Validate button remains
// the authoritative path.
export function useRunCheck(editorKey: string) {
  const { editor } = useHubs();

  return useCallback(
    async (check: CheckName): Promise<void> => {
      const doc = useEditorStore.getState().editors[editorKey];
      if (!doc) return;

      try {
        const issues = await editor.invoke<ValidationIssueDto[]>(
          "RunCheck",
          check,
          buildArchetype(editorKey, doc),
        );
        useValidationStore.getState().replaceCheckIssues(editorKey, check, issues);
      } catch {
        // Real-time check dropped; the badge and full validation are unaffected.
      }
    },
    [editor, editorKey],
  );
}

// The one place real-time checks are wired: watch the editor document and react
// to structural changes. A node added fires node-type-registered; an edge added
// fires the three edge checks; a projection or binding edit fires the four
// binding checks; any removal prunes the issues anchored to the gone elements.
// Moves, renames, and config edits change no id, so they fire nothing. Keeping
// the wiring here (not at each mutation call site) means the check policy lives
// in one file.
export function useEditorChecks(editorKey: string) {
  const runCheck = useRunCheck(editorKey);
  const nodes = useEditorStore((s) => s.editors[editorKey]?.nodes);
  const edges = useEditorStore((s) => s.editors[editorKey]?.edges);
  const projections = useEditorStore((s) => s.editors[editorKey]?.projections);
  const bindings = useEditorStore((s) => s.editors[editorKey]?.controlTriggerBindings);
  const prevRef = useRef<{
    nodeIds: Set<string>;
    edgeKeys: Set<string>;
    projectionsKey: string;
    bindingsKey: string;
  } | null>(null);

  useEffect(() => {
    const nodeList = nodes ?? [];
    const edgeList = edges ?? [];

    const current = {
      nodeIds: new Set(nodeList.map((n) => n.nodeId)),
      edgeKeys: new Set(edgeList.map((e) => edgeKey(e))),
      projectionsKey: [...(projections ?? [])].sort().join("\u0000"),
      bindingsKey: [...(bindings ?? [])]
        .map((b) => `${b.controlId}\u0000${b.triggerNodeId}`)
        .sort()
        .join("\u0001"),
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
    const bindingsChanged =
      current.projectionsKey !== prev.projectionsKey ||
      current.bindingsKey !== prev.bindingsKey;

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
    if (bindingsChanged) {
      for (const check of BINDING_CHECKS) void runCheck(check);
    }
  }, [nodes, edges, projections, bindings, editorKey, runCheck]);
}
