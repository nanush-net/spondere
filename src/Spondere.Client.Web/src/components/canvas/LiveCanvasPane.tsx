import { useInstance } from "../../queries/useInstance";
import { useArchetype } from "../../queries/useArchetype";
import { GraphCanvas } from "./GraphCanvas";

// Live canvas pane (stream viewport, read-only). Resolves the stream's instance,
// then the instance's archetype, and renders the shared canvas in read-only mode
// No store - the graph is read straight from the fetch.
//
// The fetches are chained: no hub call for the archetype runs until the
// instance's archetypeRef exists. A pane whose stream binds no instance stays
// on the placeholder without an error from the server.
export function LiveCanvasPane({ instanceRef }: { instanceRef: string | null }) {
  const { data: instance, isPending: instancePending } = useInstance(instanceRef ?? undefined);
  const { data: archetype, isPending: archetypePending } = useArchetype(
    instance?.archetypeRef,
  );

  if (instanceRef === null) {
    return <div className="pane-placeholder">No instance bound</div>;
  }

  if (instancePending || archetypePending || !instance || !archetype) {
    return <div className="pane-placeholder">Loading…</div>;
  }

  return <GraphCanvas readOnly graph={archetype.graph} notes={archetype.notes ?? null} />;
}
