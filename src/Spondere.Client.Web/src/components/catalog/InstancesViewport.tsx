import { CatalogInstances } from './CatalogInstances';
import { useNavigation } from '../shell/NavigationContext';
import { useCatalogNavStore } from '../../store/catalogNavStore';

// Instances viewport (outer tab). Every instance, promoted or not - the roster
// stays the live surface. One viewport per catalog entity, no inner tab layer.
export function InstancesViewport() {
  const { openStream, openConfig, showArchetype } = useNavigation();
  const highlightedInstanceId = useCatalogNavStore((s) => s.highlightedInstanceId);
  const filterArchetypeIds = useCatalogNavStore((s) => s.instanceFilterArchetypeIds);
  const addInstanceFilter = useCatalogNavStore((s) => s.addInstanceFilter);
  const removeInstanceFilter = useCatalogNavStore((s) => s.removeInstanceFilter);
  const highlightInstance = useCatalogNavStore((s) => s.highlightInstance);

  return (
    <div className="viewport-content">
      <div className="catalog-pane">
        <CatalogInstances
          onOpenStream={openStream}
          onOpenConfig={openConfig}
          onOpenArchetype={showArchetype}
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
