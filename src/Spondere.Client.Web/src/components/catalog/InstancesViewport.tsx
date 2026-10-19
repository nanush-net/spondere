import { CatalogInstances } from './CatalogInstances';
import { useCatalogNavStore } from '../../store/catalogNavStore';
import type { EventStream, Promoted } from '../../types/wire';

interface InstancesViewportProps {
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
  // Switch to the Archetypes viewport and blink the given archetype.
  onOpenArchetype: (archetypeId: string) => void;
}

// Instances viewport (outer tab). Every instance, promoted or not - the roster
// stays the live surface. One viewport per catalog entity, no inner tab layer.
export function InstancesViewport({
  onOpenStream,
  onOpenConfig,
  onOpenArchetype,
}: InstancesViewportProps) {
  const highlightedInstanceId = useCatalogNavStore((s) => s.highlightedInstanceId);
  const filterArchetypeIds = useCatalogNavStore((s) => s.instanceFilterArchetypeIds);
  const addInstanceFilter = useCatalogNavStore((s) => s.addInstanceFilter);
  const removeInstanceFilter = useCatalogNavStore((s) => s.removeInstanceFilter);
  const highlightInstance = useCatalogNavStore((s) => s.highlightInstance);

  return (
    <div className="viewport-content">
      <div className="catalog-pane">
        <CatalogInstances
          onOpenStream={onOpenStream}
          onOpenConfig={onOpenConfig}
          onOpenArchetype={onOpenArchetype}
          highlightedInstanceId={highlightedInstanceId}
          filterArchetypeIds={filterArchetypeIds}
          onRemoveFilter={removeInstanceFilter}
          onAddFilter={addInstanceFilter}
          onHighlightInstance={highlightInstance}
        />
      </div>
    </div>
  );
}
