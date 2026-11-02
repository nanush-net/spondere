import { CatalogArchetypes } from './CatalogArchetypes';
import { useNavigation } from '../shell/NavigationContext';
import { useCatalogNavStore } from '../../store/catalogNavStore';

// Archetypes viewport (outer tab). The entity is the surface: one viewport per
// catalog entity, so this holds the pane and nothing else - no inner tab layer,
// no catalog-level header.
export function ArchetypesViewport() {
  const { showInstancesOfArchetype, openArchetypeEditor } = useNavigation();
  const highlightedArchetypeId = useCatalogNavStore((s) => s.highlightedArchetypeId);

  return (
    <div className="viewport-content">
      <div className="catalog-pane">
        <CatalogArchetypes
          onOpenArchetypeEditor={openArchetypeEditor}
          onShowInstancesOfArchetype={showInstancesOfArchetype}
          highlightedArchetypeId={highlightedArchetypeId}
        />
      </div>
    </div>
  );
}
