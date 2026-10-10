import { useRoster } from '../../queries/useRoster';
import { useInstances } from '../../queries/useInstances';
import { useArchetypes } from '../../queries/useArchetypes';
import { CatalogInstanceRow } from './CatalogInstanceRow';
import { groupBy } from '../../lib/groupBy';
import type { EventStream, Promoted } from '../../types/wire';

interface CatalogInstancesProps {
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
  onOpenArchetype: (archetypeId: string) => void;
  highlightedInstanceId: string | null;
}

// Catalog instances tab: every instance (promoted or not), from the catalog
// query - not the roster. Each row is the catalog instance element: framed,
// with an archetype-name badge and a promoted badge, and a promote/un-promote
// button. A row action button jumps to the row's archetype.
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

  const streamsByInstanceRef = groupBy(
    (rosterData?.streams ?? []).filter((stream) => stream.instanceRef !== null),
    (stream) => stream.instanceRef as string,
  );

  return (
    <div className="catalog-list">
      {instances.map((instance) => (
        <CatalogInstanceRow
          key={instance.id}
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
