import { useRoster } from '../../queries/useRoster';
import { useInstances } from '../../queries/useInstances';
import { useArchetypes } from '../../queries/useArchetypes';
import { InstanceRow } from '../roster/InstanceRow';
import type { EventStream, Promoted } from '../../types/wire';

interface CatalogInstancesProps {
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
  onOpenArchetype: (archetypeId: string) => void;
  highlightedInstanceId: string | null;
}

// Catalog instances tab: every instance (promoted or not), from the catalog
// query - not the roster. Each row is the shared instance element (the same one
// the roster uses), in its catalog variant: framed, with a promoted badge and a
// promote/un-promote button. A chip left of the name navigates to the row's
// archetype.
export function CatalogInstances({
  onOpenStream,
  onOpenConfig,
  onOpenArchetype,
  highlightedInstanceId,
}: CatalogInstancesProps) {
  const { data: instances, isLoading } = useInstances();
  const { data: rosterData } = useRoster();
  const { data: archetypes } = useArchetypes();

  if (isLoading) {
    return <span className="catalog-empty">Loading…</span>;
  }

  if (!instances || instances.length === 0) {
    return <span className="catalog-empty">No instances.</span>;
  }

  const archetypeNameById = new Map<string, string>();
  for (const archetype of archetypes ?? []) {
    archetypeNameById.set(archetype.id, archetype.name ?? archetype.id.slice(0, 8));
  }

  const promotedByInstanceRef = new Map<string, Promoted>();
  for (const promoted of rosterData?.promoted ?? []) {
    promotedByInstanceRef.set(promoted.instanceRef, promoted);
  }

  const streamsByInstanceRef = new Map<string, EventStream[]>();
  for (const stream of rosterData?.streams ?? []) {
    if (stream.instanceRef === null) continue;
    const existing = streamsByInstanceRef.get(stream.instanceRef);
    if (existing) existing.push(stream);
    else streamsByInstanceRef.set(stream.instanceRef, [stream]);
  }

  return (
    <div className="catalog-list">
      {instances.map((instance) => (
        <InstanceRow
          key={instance.id}
          variant="catalog"
          instance={instance}
          promoted={promotedByInstanceRef.get(instance.id) ?? null}
          streams={streamsByInstanceRef.get(instance.id) ?? []}
          onOpenStream={onOpenStream}
          onOpenConfig={onOpenConfig}
          archetypeName={archetypeNameById.get(instance.archetypeRef)}
          onOpenArchetype={() => onOpenArchetype(instance.archetypeRef)}
          highlighted={highlightedInstanceId === instance.id}
        />
      ))}
    </div>
  );
}
