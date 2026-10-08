import { useInstance } from "../../queries/useInstance";
import { useArchetype } from "../../queries/useArchetype";
import { GraphCanvas } from "./GraphCanvas";

// Live canvas pane (stream viewport, read-only). Resolves the stream's instance,
// then the instance's archetype, and renders the shared canvas in read-only mode
// (D-UI-004, D-UI-015). No store - the graph is read straight from the fetch.
export function LiveCanvasPane({ instanceRef }: { instanceRef: string | null }) {
  const { data: instance, isLoading: instanceLoading } = useInstance(instanceRef ?? "");
  const { data: archetype, isLoading: archetypeLoading } = useArchetype(
    instance?.archetypeRef ?? "",
  );

  if (instanceRef === null) {
    return <div className="pane-placeholder">No instance bound</div>;
  }

  if (instanceLoading || archetypeLoading || !instance || !archetype) {
    return <div className="pane-placeholder">Loading…</div>;
  }

  return <GraphCanvas readOnly graph={archetype.graph} />;
}
