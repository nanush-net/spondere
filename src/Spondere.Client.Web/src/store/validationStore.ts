import { create } from "zustand";
import type { ValidationIssueDto, ValidationResultDto } from "../types/editor";
import { edgeKey } from "../lib/graphTranslate";
import type { GraphEdge, GraphNode } from "../types/graph";

// Validation state per editor. One result set, three renderers read it (canvas
// markers, inspector, report panel). Full validation replaces the
// set; real-time check results merge in per issue key. The validated
// hash itself lives on editorStore.lastValidatedHash (the single source the
// badge and stale-clearing read) - this store holds only the issues.
//
// The back-edge keys come from the same pass. They are not issues: they are what
// validation learned about the graph, and the canvas reads them to draw a loop's
// closing edge as the loop it is.
interface ValidationState {
  issues: Record<string, ValidationIssueDto[]>;
  backEdgeKeys: Record<string, string[]>;

  // Replace the whole set with a full validation result.
  setFullResult: (editorKey: string, result: ValidationResultDto) => void;

  // Merge one real-time check result. An issue replaces any prior issue for the
  // same key + check; a null result clears that key + check (the check passed).
  mergeCheck: (editorKey: string, check: string, issue: ValidationIssueDto | null) => void;

  // Drop every issue anchored to a node or edge no longer present in the graph
  // (removeNode removes the node and its edges; disconnectPorts removes an
  // edge). Called after a removal mutation.
  pruneToGraph: (editorKey: string, nodes: GraphNode[], edges: GraphEdge[]) => void;

  clearEditor: (editorKey: string) => void;
}

// An issue's identity: the check plus the graph element it points at. One issue
// per (check, key); a re-run replaces it.
function issueId(issue: ValidationIssueDto): string {
  return `${issue.check}::${issue.key ?? ""}`;
}

export const useValidationStore = create<ValidationState>()((set) => ({
  issues: {},
  backEdgeKeys: {},

  setFullResult: (editorKey, result) =>
    set((s) => ({
      issues: { ...s.issues, [editorKey]: result.issues },
      backEdgeKeys: { ...s.backEdgeKeys, [editorKey]: result.backEdges },
    })),

  mergeCheck: (editorKey, check, issue) =>
    set((s) => {
      const current = s.issues[editorKey] ?? [];
      const id = `${check}::${issue?.key ?? ""}`;
      const without = current.filter((i) => issueId(i) !== id);
      const issues = issue ? [...without, issue] : without;
      return { issues: { ...s.issues, [editorKey]: issues } };
    }),

  // The back-edge set is not pruned: it is what the last validation pass said
  // about the graph it saw, and a removal invalidates the whole pass rather than
  // one key. The next pass replaces it.
  pruneToGraph: (editorKey, nodes, edges) =>
    set((s) => {
      const current = s.issues[editorKey];
      if (!current) return s;

      const liveKeys = new Set<string>(nodes.map((n) => n.nodeId));
      for (const edge of edges) liveKeys.add(edgeKey(edge));

      // Keep graph-wide issues (null key) and issues on live elements.
      const issues = current.filter((i) => i.key === null || liveKeys.has(i.key));
      if (issues.length === current.length) return s;
      return { issues: { ...s.issues, [editorKey]: issues } };
    }),

  clearEditor: (editorKey) =>
    set((s) => {
      const issues = { ...s.issues };
      const backEdgeKeys = { ...s.backEdgeKeys };
      delete issues[editorKey];
      delete backEdgeKeys[editorKey];
      return { issues, backEdgeKeys };
    }),
}));
